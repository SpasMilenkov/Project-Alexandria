using System.Text;
using Alexandria.Common;
using Alexandria.Common.Exceptions.Infrastructure;
using Alexandria.Common.Services;
using Alexandria.Common.Settings;
using Alexandria.Data.Models.Enumerators;
using Alexandria.Dto.Jobs;
using Microsoft.Extensions.Options;

namespace Alexandria.Services.Monitoring;

public class JobRequeueService(
    IUnitOfWork unitOfWork,
    IPreviewService previewService,
    IOutbox outbox,
    IMessageBrokerStatus brokerStatus,
    IOptions<JobRecoveryOptions> options) : IJobRequeueService
{
    internal const string TranspilationRoutingKey = "transpilation.job";
    internal const string LyricsRoutingKey = "lyrics.job";
    internal const string EnrichRoutingKey = "media-metadata.enrich";
    internal const string SupersededError = "superseded by manual requeue";

    public async Task<JobRequeueOutcome> RequeueAsync(Guid jobId, CancellationToken ct)
    {
        var job = await unitOfWork.Jobs.GetByIdAsync(jobId, ct);
        if (job is null || job.DeletedAt is not null)
            return JobRequeueOutcome.NotFound;

        // A broker that is only down is fine: the outbox holds the message until it is back.
        MessageBrokerUnavailableException.ThrowIfDisabled(brokerStatus);

        return job.Type switch
        {
            JobType.MediaPreview or JobType.DocumentPreview => await RequeuePreviewAsync(job.Id, job.Type, ct),
            JobType.Transpilation => await ResetAndEnqueueAsync(job.Id, job.Type, TranspilationRoutingKey, ct),
            JobType.LyricsFetch => await RequeueLyricsAsync(job.Id, ct),
            JobType.MetadataEnrichment => await RequeueEnrichmentAsync(job.Id, job.Status, ct),
            _ => JobRequeueOutcome.Unsupported
        };
    }

    public async Task<int> RequeueFailedAsync(JobType type, int limit, CancellationToken ct)
    {
        MessageBrokerUnavailableException.ThrowIfDisabled(brokerStatus);

        var requeued = 0;
        foreach (var jobId in await FindFailedJobIdsAsync(type, Math.Clamp(limit, 1, 500), ct))
        {
            if (await RequeueAsync(jobId, ct) == JobRequeueOutcome.Requeued)
                requeued++;
        }

        return requeued;
    }

    // Oldest first, so repeated calls work through a backlog larger than the limit.
    private async Task<IReadOnlyList<Guid>> FindFailedJobIdsAsync(JobType type, int limit, CancellationToken ct)
    {
        // Each enrichment retry is a new job, so a file can leave failed jobs behind after it
        // succeeded. Only files that are still failed are worth analysing again.
        if (type == JobType.MetadataEnrichment)
        {
            var failures = await unitOfWork.EssentiaBatchFiles.GetCurrentFailuresAsync(ct);
            return failures.OrderBy(f => f.LastAttemptAt).Take(limit).Select(f => f.JobId).ToList();
        }

        var failed = await unitOfWork.Jobs.FindJobsAsync(
            new JobQuery { Status = JobStatus.Failed, Type = type, PageSize = limit }, ct);
        return failed.Items.Select(j => j.Id).ToList();
    }

    private Task<JobRequeueOutcome> RequeuePreviewAsync(Guid jobId, JobType type, CancellationToken ct)
        => unitOfWork.InTransactionAsync(async () =>
        {
            if (!await TryResetAsync(jobId, type, ct))
                return JobRequeueOutcome.NotEligible;

            if (await previewService.RepublishJobAsync(jobId, ct))
                return JobRequeueOutcome.Requeued;

            await unitOfWork.Jobs.UpdateStatusAsync(jobId, JobStatus.Failed,
                errorDetail: JobRecoveryService.SourceGoneError, ct: ct);
            await unitOfWork.Jobs.MarkNonRetryableAsync(jobId, ct);
            return JobRequeueOutcome.SourceUnavailable;
        }, ct);

    private async Task<JobRequeueOutcome> RequeueLyricsAsync(Guid jobId, CancellationToken ct)
    {
        var lyrics = await unitOfWork.Lyrics.GetByJobIdAsync(jobId, ct);
        if (lyrics is null)
            return JobRequeueOutcome.SourceUnavailable;

        if (lyrics.SourceProvider == LyricsProvider.Manual)
            return JobRequeueOutcome.NotEligible;

        return await unitOfWork.InTransactionAsync(async () =>
        {
            if (!await TryResetAsync(jobId, JobType.LyricsFetch, ct))
                return JobRequeueOutcome.NotEligible;

            // The tracked row is saved without Update() so its included Job is not written back
            // over the reset that just happened.
            lyrics.Status = LyricsStatus.PendingFetch;
            lyrics.FetchedAt = null;
            await unitOfWork.SaveChangesAsync(ct);

            await EnqueueJobAsync(jobId, LyricsRoutingKey, ct);
            return JobRequeueOutcome.Requeued;
        }, ct);
    }

    // Enrichment attempts are immutable batch rows: a retry is a fresh trigger for the file,
    // which the media-metadata pipeline turns into a new job.
    private async Task<JobRequeueOutcome> RequeueEnrichmentAsync(Guid jobId, JobStatus status, CancellationToken ct)
    {
        if (status is not (JobStatus.Failed or JobStatus.Cancelled))
            return JobRequeueOutcome.NotEligible;

        var attempt = await unitOfWork.EssentiaBatchFiles.FirstOrDefaultAsync(f => f.JobId == jobId, ct);
        if (attempt is null)
            return JobRequeueOutcome.SourceUnavailable;

        // The file has been tried again since, so this attempt no longer says how it is doing.
        if (!await unitOfWork.EssentiaBatchFiles.IsNewestAttemptAsync(jobId, ct))
            return JobRequeueOutcome.NotEligible;

        return await unitOfWork.InTransactionAsync(async () =>
        {
            await outbox.EnqueueAsync(EnrichRoutingKey, Encoding.UTF8.GetBytes(attempt.FileId.ToString()), ct);

            // Retire every failed attempt, not only the newest, so the file leaves the failed list and
            // gets all its automatic retries back; the new trigger creates its own job.
            var failedAttempts = await unitOfWork.EssentiaBatchFiles.FindAsync(
                f => f.FileId == attempt.FileId && f.DeletedAt == null && f.Job.Status == JobStatus.Failed, ct);

            // One by one, because the bulk update would move their finish times to now.
            foreach (var failedJobId in failedAttempts.Select(f => f.JobId).ToList())
            {
                await unitOfWork.Jobs.UpdateStatusAsync(failedJobId, JobStatus.Cancelled,
                    errorDetail: SupersededError, ct: ct);
            }

            return JobRequeueOutcome.Requeued;
        }, ct);
    }

    private Task<JobRequeueOutcome> ResetAndEnqueueAsync(
        Guid jobId, JobType type, string routingKey, CancellationToken ct)
        => unitOfWork.InTransactionAsync(async () =>
        {
            if (!await TryResetAsync(jobId, type, ct))
                return JobRequeueOutcome.NotEligible;

            await EnqueueJobAsync(jobId, routingKey, ct);
            return JobRequeueOutcome.Requeued;
        }, ct);

    private Task EnqueueJobAsync(Guid jobId, string routingKey, CancellationToken ct)
        => outbox.EnqueueJobAsync(routingKey, jobId, ct);

    private Task<bool> TryResetAsync(Guid jobId, JobType type, CancellationToken ct)
        => unitOfWork.Jobs.TryResetForManualRequeueAsync(jobId, DateTime.UtcNow - StalledThreshold(type), ct);

    internal TimeSpan StalledThreshold(JobType type)
    {
        var config = options.Value;
        var minutes = type switch
        {
            JobType.Transpilation => config.TranspilationStalledMinutes,
            JobType.LyricsFetch => config.LyricsStalledMinutes,
            _ => config.PreviewStalledMinutes
        };

        return TimeSpan.FromMinutes(Math.Max(minutes, 1));
    }
}