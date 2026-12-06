using Alexandria.Common;
using Alexandria.Common.Config;
using Alexandria.Common.Services;
using Alexandria.Data.Models;
using Alexandria.Data.Models.Enumerators;
using Alexandria.Dto.Files;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;

namespace Alexandria.Services.Preview;

public class PreviewService(
    IContentStorageService storageService,
    IPreviewArtifactService previewArtifacts,
    IOutbox outbox,
    IMessageBrokerStatus brokerStatus,
    IUnitOfWork unitOfWork,
    ITextPreviewService textPreviewService,
    IArchivePreviewService archivePreviewService,
    IMemoryCache memoryCache,
    InlinePreviewCache inlinePreviews,
    IOptions<ProcessingCapabilities>? capabilities = null) : IPreviewService
{
    private readonly ProcessingCapabilities _capabilities = capabilities?.Value ?? new();

    private static readonly TimeSpan JobInFlightTtl = TimeSpan.FromMinutes(10);

    private static string JobKey(Guid versionId) => $"preview-job:{versionId}";

    // Returns true if this call is the one that should start the job (no job was in flight).
    // Returns false if a job is already marked as running for this version.
    private bool TryStartJob(Guid versionId)
    {
        var key = JobKey(versionId);
        if (memoryCache.TryGetValue(key, out _))
            return false;

        memoryCache.Set(key, true, new MemoryCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = JobInFlightTtl,
            Size = 1
        });
        return true;
    }

    private void ClearJob(Guid versionId)
    {
        var key = JobKey(versionId);
        if (memoryCache.TryGetValue(key, out _))
            memoryCache.Remove(key);
    }

    // Creates (or requeues) the durable preview job and publishes its id.
    // Returns the job id, or null when equivalent work is already in flight.
    // Terminal jobs are requeued in place (same id, clean queued lifecycle)
    // instead of spawning a second job for the same version/kind/owner.
    private async Task<Guid?> DispatchPreviewJobAsync(
        Guid versionId, Guid userId, PreviewKind kind, string routingKey, JobType jobType,
        CancellationToken ct)
    {
        if (jobType == JobType.DocumentPreview && !_capabilities.DocumentPreviews)
            return null;

        if (jobType == JobType.MediaPreview && !_capabilities.MediaPreviews
            && routingKey.StartsWith("image.", StringComparison.Ordinal))
            return null;

        // Preview and thumbnail reads trigger dispatch. Without a broker nothing would render the
        // job, so they skip without creating rows and drop the in-flight marker. A broker that is
        // only down does not stop dispatch: the outbox sends the job once it is back.
        if (!brokerStatus.IsEnabled)
        {
            ClearJob(versionId);
            return null;
        }

        var existing = await unitOfWork.PreviewJobs.FirstOrDefaultAsync(
            j => j.VersionId == versionId && j.Kind == kind && j.UserId == userId && j.DeletedAt == null, ct);

        if (existing is not null)
        {
            if (existing.Job.Status is JobStatus.Queued or JobStatus.Processing)
                return null;

            if (!_capabilities.MediaPreviews && existing.Job.Status == JobStatus.Ready
                && routingKey.StartsWith("media.", StringComparison.Ordinal))
                return null;

            if (!await RequeueExistingAsync(existing.JobId, routingKey, ct))
                return null;

            return existing.JobId;
        }

        return await CreateJobAsync(versionId, userId, kind, routingKey, jobType, ct);
    }

    // The status read above can be stale: a worker may have claimed the job since. The
    // conditional requeue only wins while the job is still finished, so two workers never
    // render the same preview.
    private Task<bool> RequeueExistingAsync(Guid jobId, string routingKey, CancellationToken ct)
        => unitOfWork.InTransactionAsync(async () =>
        {
            if (!await unitOfWork.Jobs.TryRequeueFinishedAsync(jobId, ct))
                return false;

            await EnqueueAsync(jobId, routingKey, ct);
            return true;
        }, ct);

    private async Task<Guid?> CreateJobAsync(
        Guid versionId, Guid userId, PreviewKind kind, string routingKey, JobType jobType,
        CancellationToken ct)
    {
        var job = new Job
        {
            Id = Guid.NewGuid(),
            Status = JobStatus.Queued,
            Type = jobType,
            UserId = userId
        };

        await unitOfWork.BeginTransactionAsync(ct);

        try
        {
            await unitOfWork.Jobs.AddAsync(job, ct);

            if (!await TryAddPreviewJobAsync(job.Id, versionId, kind, userId, ct))
            {
                // Lost a dispatch race on the (version, kind, owner) unique index. Rolling back
                // drops this job row too, and the winner's delivery does the work.
                await unitOfWork.RollbackAsync(CancellationToken.None);
                return null;
            }

            await EnqueueAsync(job.Id, routingKey, ct);
            await unitOfWork.CommitAsync(ct);
        }
        catch
        {
            await unitOfWork.RollbackAsync(CancellationToken.None);
            throw;
        }

        return job.Id;
    }

    private async Task<bool> TryAddPreviewJobAsync(
        Guid jobId, Guid versionId, PreviewKind kind, Guid userId, CancellationToken ct)
    {
        try
        {
            await unitOfWork.PreviewJobs.AddAsync(new PreviewJob
            {
                Id = Guid.NewGuid(),
                JobId = jobId,
                VersionId = versionId,
                Kind = kind,
                UserId = userId,
                CreatedAt = DateTime.UtcNow
            }, ct);

            return true;
        }
        catch (DbUpdateException)
        {
            return false;
        }
    }

    private Task EnqueueAsync(Guid jobId, string routingKey, CancellationToken ct)
        => outbox.EnqueueJobAsync(routingKey, jobId, ct);

    /// <inheritdoc/>
    public async Task<bool> RepublishJobAsync(Guid jobId, CancellationToken ct = default)
    {
        var previewJob = await unitOfWork.PreviewJobs.GetByJobIdAsync(jobId, ct);
        if (previewJob is null)
            return false;

        // Files are soft deleted, so the lookups below still find a deleted file's version.
        var version = await unitOfWork.FileVersions.FirstOrDefaultAsync(
            v => v.Id == previewJob.VersionId && v.DeletedAt == null, ct);
        if (version is null)
            return false;

        var mimeType = await unitOfWork.Files.GetMimeTypeByVersionIdAsync(previewJob.VersionId, ct);
        if (mimeType is null)
            return false;

        var routingKey = WorkerRoutingKey(storageService.CategorizeFile(mimeType), mimeType);
        if (routingKey is null)
            return false;

        await EnqueueAsync(jobId, routingKey, ct);
        return true;
    }

    // Mirrors the dispatch routing below: only categories rendered by a preview worker have a queue.
    internal static string? WorkerRoutingKey(FileCategory category, string mimeType)
    {
        var separator = mimeType.IndexOf('/');
        var subType = separator >= 0 ? mimeType[(separator + 1)..] : mimeType;

        return category switch
        {
            FileCategory.Image => $"image.{subType}",
            FileCategory.Document or FileCategory.Spreadsheet or FileCategory.Presentation or FileCategory.Pdf
                => $"document.{subType}",
            FileCategory.Audio or FileCategory.Video => $"media.{subType}",
            _ => null
        };
    }

    /// <inheritdoc/>
    public async Task<PreviewResultDto?> GetPreviewUrlAsync(Guid versionId, Guid ownerId,
        CancellationToken ct = default)
    {
        var contentHash = await unitOfWork.Files.VersionBelongsToUserAsync(versionId, ownerId, ct);
        if (contentHash is null)
            throw new InvalidOperationException("No file found for preview generation");

        if (await unitOfWork.FileVersions.IsEncryptedAsync(versionId, ct)) return null;

        if (!await unitOfWork.FileVersions.IsPromotedAsync(versionId, ct))
            return new PreviewResultDto(null, null);

        var cachedUrl = await previewArtifacts.GetCachedPreview(versionId, PreviewKind.Preview, ct);
        if (cachedUrl is not null)
        {
            ClearJob(versionId);
            return new PreviewResultDto(cachedUrl, null);
        }

        //TODO: get only the mimetype from the version instead of the whole file
        var fileData = await unitOfWork.Files.FirstOrDefaultAsync(f => f.Versions.Any(v => v.Id == versionId), ct);
        if (fileData is null) return null;

        var category = storageService.CategorizeFile(fileData.MimeType);

        switch (category)
        {
            case FileCategory.Image:
                if (TryStartJob(versionId))
                    await DispatchPreviewJobAsync(versionId, ownerId, PreviewKind.Preview,
                        $"image.{fileData.MimeType.Split('/')[1]}", JobType.MediaPreview, ct);
                return null;

            case FileCategory.Document:
            case FileCategory.Spreadsheet:
            case FileCategory.Presentation:
            case FileCategory.Pdf:
                if (TryStartJob(versionId))
                    await DispatchPreviewJobAsync(versionId, ownerId, PreviewKind.Preview,
                        $"document.{fileData.MimeType.Split('/')[1]}", JobType.DocumentPreview, ct);
                return null;

            case FileCategory.Archive:
            case FileCategory.Text:
                return await GetInlinePreviewAsync(versionId, fileData.OwnerId, fileData.Name, category, ct);

            case FileCategory.Audio:
            case FileCategory.Video:
                if (TryStartJob(versionId))
                    await DispatchPreviewJobAsync(versionId, ownerId, PreviewKind.Preview,
                        $"media.{fileData.MimeType.Split('/')[1]}", JobType.MediaPreview, ct);
                return null;

            default:
                return new PreviewResultDto(null, null);
        }
    }

    // Archive and text previews are built here rather than by a worker, so a cached result saves
    // the download and the parse on every later open.
    private async Task<PreviewResultDto> GetInlinePreviewAsync(
        Guid versionId, Guid ownerId, string fileName, FileCategory category, CancellationToken ct)
    {
        if (inlinePreviews.TryGet(versionId, fileName, out var cached))
            return cached;

        var preview = category == FileCategory.Archive
            ? await BuildArchivePreviewAsync(versionId, ownerId, fileName, ct)
            : await BuildTextPreviewAsync(versionId, ownerId, fileName, ct);

        inlinePreviews.Set(versionId, fileName, preview);
        return preview;
    }

    private async Task<PreviewResultDto> BuildArchivePreviewAsync(
        Guid versionId, Guid ownerId, string fileName, CancellationToken ct)
    {
        await using var archiveStream = await storageService.DownloadSeekableFile(versionId, ownerId, ct);
        var archivePreview = await archivePreviewService.GenerateArchivePreviewAsync(archiveStream, fileName, ct);

        return new PreviewResultDto(null, null, archivePreview.data);
    }

    private async Task<PreviewResultDto> BuildTextPreviewAsync(
        Guid versionId, Guid ownerId, string fileName, CancellationToken ct)
    {
        // The download stream is not seekable, so the size has to come from the version row.
        var version = await unitOfWork.FileVersions.GetByIdAsync(versionId, ct);

        await using var fileStream = await storageService.DownloadFile(versionId, ownerId, ct);
        var textPreview = await textPreviewService.GenerateHighlightedPreviewAsync(
            fileStream, fileName, version?.Size, ct: ct);

        return new PreviewResultDto(null, textPreview);
    }

    /// <inheritdoc/>
    public async Task GeneratePreviewAsync(Guid versionId, Guid userId, PreviewKind kind = PreviewKind.Preview,
        CancellationToken ct = default)
    {
        var contentHash = await unitOfWork.Files.VersionBelongsToUserAsync(versionId, userId, ct);
        if (contentHash is null)
            throw new InvalidOperationException("No file found for preview generation");

        if (await unitOfWork.FileVersions.IsEncryptedAsync(versionId, ct))
            return;

        var cachedUrl = await previewArtifacts.GetCachedPreview(versionId, kind, ct);
        if (cachedUrl is not null)
        {
            ClearJob(versionId);
            return;
        }

        var fileData = await unitOfWork.Files.FirstOrDefaultAsync(f => f.Versions.Any(v => v.Id == versionId), ct)
                       ?? throw new InvalidOperationException("No file found for preview generation");

        var category = storageService.CategorizeFile(fileData.MimeType);
        var subType = fileData.MimeType.Split('/')[1];

        switch (category)
        {
            case FileCategory.Image:
                if (TryStartJob(versionId))
                    await DispatchPreviewJobAsync(versionId, userId, kind,
                        $"image.{subType}", JobType.MediaPreview, ct);
                break;

            case FileCategory.Document:
            case FileCategory.Spreadsheet:
            case FileCategory.Presentation:
            case FileCategory.Pdf:
                if (TryStartJob(versionId))
                    await DispatchPreviewJobAsync(versionId, userId, kind,
                        $"document.{subType}", JobType.DocumentPreview, ct);
                break;

            case FileCategory.Audio:
            case FileCategory.Video:
                if (TryStartJob(versionId))
                    await DispatchPreviewJobAsync(versionId, userId, kind,
                        $"media.{subType}", JobType.MediaPreview, ct);
                break;

            // Archive listings and text previews are built when a preview opens; nothing is stored ahead.
            case FileCategory.Archive:
            case FileCategory.Text:
            case FileCategory.Unknown:
                break;

            default:
                throw new ArgumentOutOfRangeException();
        }
    }

    public async Task<string?> GetThumbnailAsync(Guid versionId, Guid userId, CancellationToken ct = default)
    {
        var hash = await unitOfWork.Files.VersionBelongsToUserAsync(versionId, userId, ct);
        if (hash is null)
            throw new InvalidOperationException("No file found for preview generation");

        if (await unitOfWork.FileVersions.IsEncryptedAsync(versionId, ct)
            || !await unitOfWork.FileVersions.IsPromotedAsync(versionId, ct))
            return null;

        var cachedThumbnail = await previewArtifacts.GetCachedPreview(versionId, PreviewKind.Thumbnail, ct);
        if (cachedThumbnail is not null)
        {
            ClearJob(versionId);
            return cachedThumbnail;
        }

        // no thumbnail yet, either a pre-migration file or generation hasn't run,
        // trigger the same generation path GeneratePreviewAsync uses, it produces
        // preview + thumbnail together regardless of which one was actually missing
        await GeneratePreviewAsync(versionId, userId, PreviewKind.Thumbnail, ct);
        return null;
    }
}
