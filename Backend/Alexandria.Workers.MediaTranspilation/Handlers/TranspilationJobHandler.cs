using System.Data;
using Alexandria.Common;
using Alexandria.Common.Exceptions.Transpilation;
using Alexandria.Common.Services;
using Alexandria.Data.Models.Enumerators;
using Alexandria.Dto.Files.Streaming;
using Directory = System.IO.Directory;

namespace Alexandria.Workers.MediaTranspilation.Handlers;

public partial class TranspilationJobHandler(
    ITranspilationJobService jobService,
    IStreamingRepresentationService representationService,
    IContentStorageService storage,
    IVideoTranspilationService videoTranspilation,
    IAudioTranspilationService audioTranspilation,
    IUnitOfWork unitOfWork,
    ILogger<TranspilationJobHandler> logger)
{
    public async Task HandleAsync(Guid jobId, CancellationToken ct = default)
    {
        // Checked before claiming: a job without its transpilation row can never succeed, and
        // claiming first would strand it in Processing while the message loops forever.
        var transpilation = await unitOfWork.TranspilationJobs.GetByJobIdAsync(jobId, ct);
        if (transpilation is null)
        {
            LogTranspilationRowMissing(logger, jobId);
            await unitOfWork.Jobs.UpdateStatusAsync(jobId, JobStatus.Failed,
                errorDetail: "transpilation record missing", ct: ct);
            await unitOfWork.Jobs.MarkNonRetryableAsync(jobId, ct);
            return;
        }

        var claimed = await unitOfWork.Jobs.TryClaimJobAsync(jobId, ct);
        if (!claimed)
            return;

        var mediaDir = transpilation.IsVideo ? "v" : "a";
        var codecStr = transpilation.IsVideo ? "h264" : "opus";
        var jobDir = Path.Combine(Path.GetTempPath(), jobId.ToString());
        var repDir = Path.Combine(jobDir, mediaDir, codecStr);
        var inputPath = Path.Combine(jobDir, "source");

        List<Guid> representationIds = [];

        try
        {
            Directory.CreateDirectory(repDir);

            LogDownloadingSource(logger, jobId, transpilation.VersionId);

            var version = await unitOfWork.FileVersions.FirstOrDefaultAsync(v => v.Id == transpilation.VersionId, ct) ??
                          throw new VersionNotFoundException();

            await storage.DownloadContentObjectAsync(version.ContentObjectId, inputPath, ct);

            LogTranspilationRunning(logger, jobId, transpilation.IsVideo);

            if (!string.IsNullOrEmpty(transpilation.SegmentPrefix))
            {
                await DeleteOldSegmentsUnlessSharedAsync(jobId, transpilation.Id, transpilation.SegmentPrefix, ct);
                await representationService.DeleteByTranspilationIdAsync(transpilation.Id, ct);
            }

            var output = transpilation.IsVideo
                ? await videoTranspilation.TranspileAsync(jobId, inputPath, repDir, transpilation.VideoRungs, ct)
                : await audioTranspilation.TranspileAsync(jobId, inputPath, repDir, transpilation.AudioRungs, ct);

            var segmentPrefix = await ChooseSegmentPrefixAsync(
                transpilation.Id, $"{transpilation.VersionId}/{mediaDir}/{codecStr}", ct);

            LogUploadingOutput(logger, jobId, segmentPrefix);
            await storage.UploadStreamingOutputAsync(output.RootDirectory, segmentPrefix, ct);

            // Local segment files are still on disk: attribute bytes to lanes now so
            // new representations carry sizes from birth. Lanes without matching
            // files stay at zero and are picked up by the size backfill.
            var laneSizes = MeasureLaneSizes(output.RootDirectory);

            var representations = await representationService.CreateRepresentationsAsync(
                output.Lanes.Select((lane, index) => new CreateStreamingRepresentationRequest
                {
                    TranspilationId = transpilation.Id,
                    Codec = lane.Codec,
                    BitrateKbps = lane.BitrateKbps,
                    Width = lane.Width,
                    Height = lane.Height,
                    Size = laneSizes.GetValueOrDefault(index)
                }).ToList(), ct);

            representationIds = representations.Select(r => r.Id).ToList();

            await representationService.MarkAllReadyAsync(representationIds, ct);

            // Persist the TranspilationJob-specific field before flipping Job.Status,
            // so a Ready status is never observable before SegmentPrefix is in place.
            transpilation.SegmentPrefix = segmentPrefix;
            await unitOfWork.SaveChangesAsync(ct);

            await unitOfWork.Jobs.UpdateStatusAsync(jobId, JobStatus.Ready, 100, ct: ct);

            LogJobCompleted(logger, jobId);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Worker shutdown, not a job failure: hand the job back so the redelivered
            // message can claim it after restart.
            await unitOfWork.Jobs.ReleaseClaimAsync(jobId, CancellationToken.None);
            if (representationIds.Count > 0)
                await representationService.MarkAllFailedAsync(representationIds, CancellationToken.None);
            throw;
        }
        catch (TranspilationCancelledException)
        {
            await representationService.MarkAllFailedAsync(representationIds, ct);
            await unitOfWork.Jobs.UpdateStatusAsync(jobId, JobStatus.Cancelled, ct: ct);
        }
        catch (Exception ex)
        {
            if (representationIds.Count > 0)
                try
                {
                    await representationService.MarkAllFailedAsync(representationIds, ct);
                }
                catch (Exception cleanupEx)
                {
                    LogRepresentationMarkFailedError(logger, cleanupEx, jobId);
                }

            try
            {
                await unitOfWork.Jobs.UpdateStatusAsync(jobId, JobStatus.Failed, errorDetail: ex.Message, ct: ct);
            }
            catch (Exception cleanupEx)
            {
                LogJobMarkFailedError(logger, cleanupEx, jobId);
            }
        }
        finally
        {
            if (Directory.Exists(jobDir))
                try
                {
                    Directory.Delete(jobDir, true);
                    LogLocalOutputCleaned(logger, jobId, jobDir);
                }
                catch (Exception cleanupEx)
                {
                    LogLocalOutputCleanupFailed(logger, cleanupEx, jobId, jobDir);
                }
        }
    }

    private async Task DeleteOldSegmentsUnlessSharedAsync(Guid jobId, Guid transpilationId, string segmentPrefix,
        CancellationToken ct)
    {
        if (await unitOfWork.TranspilationJobs.IsSegmentPrefixUsedByOthersAsync(segmentPrefix, transpilationId, ct))
        {
            LogOldSegmentsShared(logger, jobId, segmentPrefix);
            return;
        }

        LogCleaningUpOldSegments(logger, jobId, segmentPrefix);
        await storage.DeleteStreamingOutputByPrefixAsync(segmentPrefix, ct);
    }

    // Uploading over a prefix another transcode plays from would swap its segments mid-playback
    // and leave its representations describing output it no longer has. The fresh prefix keeps
    // the version id first, because stream-check authorizes the version named in the path.
    private async Task<string> ChooseSegmentPrefixAsync(Guid transpilationId, string defaultPrefix,
        CancellationToken ct)
    {
        if (!await unitOfWork.TranspilationJobs.IsSegmentPrefixUsedByOthersAsync(defaultPrefix, transpilationId, ct))
            return defaultPrefix;

        return $"{defaultPrefix}-{Guid.NewGuid():N}";
    }

    private static Dictionary<int, long> MeasureLaneSizes(string rootDirectory)
    {
        var sizes = new Dictionary<int, long>();
        foreach (var file in Directory.GetFiles(rootDirectory, "*", SearchOption.AllDirectories))
        {
            if (!DashSegmentClassifier.TryGetLaneIndex(file, out var lane))
                continue;
            sizes[lane] = sizes.GetValueOrDefault(lane) + new FileInfo(file).Length;
        }

        return sizes;
    }
}