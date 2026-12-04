using Alexandria.Common;
using Alexandria.Common.Config;
using Alexandria.Common.Exceptions.Infrastructure;
using Alexandria.Common.Exceptions.Transpilation;
using Alexandria.Common.Services;
using Alexandria.Data.Models;
using Alexandria.Data.Models.Enumerators;
using Alexandria.Dto.Extensions;
using Alexandria.Dto.Files;
using Alexandria.Dto.Files.Streaming;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Alexandria.Services.Streaming;

public partial class TranspilationJobService(
    IUnitOfWork unitOfWork,
    IOutbox outbox,
    IMessageBrokerStatus brokerStatus,
    ILogger<TranspilationJobService> logger,
    IOptions<ProcessingCapabilities>? capabilities = null) : ITranspilationJobService
{
    private const string TranspilationRoutingKey = "transpilation.job";

    private readonly ProcessingCapabilities _capabilities = capabilities?.Value ?? new();

    private static readonly IReadOnlyDictionary<JobStatus, IReadOnlySet<JobStatus>>
        AllowedTransitions =
            new Dictionary<JobStatus, IReadOnlySet<JobStatus>>
            {
                [JobStatus.Queued] = new HashSet<JobStatus>
                    { JobStatus.Processing, JobStatus.Cancelled },
                [JobStatus.Processing] = new HashSet<JobStatus>
                {
                    JobStatus.Ready, JobStatus.Failed, JobStatus.CancellationRequested
                },
                [JobStatus.CancellationRequested] = new HashSet<JobStatus>
                    { JobStatus.Cancelled },
                [JobStatus.Ready] = new HashSet<JobStatus> { JobStatus.Queued },
                [JobStatus.Failed] = new HashSet<JobStatus> { JobStatus.Queued },
                [JobStatus.Cancelled] = new HashSet<JobStatus> { JobStatus.Queued },
                [JobStatus.Partial] = new HashSet<JobStatus> { JobStatus.Queued },
            };

    /// <inheritdoc/>
    public async Task<TranspilationJobDto> CreateJobAsync(
        Guid versionId,
        Guid userId,
        AudioRung[] audioRungs,
        VideoRung[] videoRungs,
        CancellationToken ct = default)
    {
        EnsureTranspilationAvailable();
        MessageBrokerUnavailableException.ThrowIfDisabled(brokerStatus);

        var isVideo = await unitOfWork.ContentObjects.IsVideo(versionId, userId, ct);

        var activeJob = await unitOfWork.TranspilationJobs.GetActiveJobForVersionAsync(versionId, ct);
        if (activeJob is not null)
            throw new TranspilationJobConflictException(versionId, activeJob.Id);

        var job = new Job
        {
            Id = Guid.NewGuid(),
            Status = JobStatus.Queued,
            ProgressPercent = 0,
            RetryCount = 0,
            Type = JobType.Transpilation,
            UserId = userId,
        };

        var transpilation = new TranspilationJob
        {
            Id = Guid.NewGuid(),
            VersionId = versionId,
            IsVideo = isVideo,
            JobId = job.Id,
            AudioRungs = audioRungs.Length == 0 && !isVideo
                ? [AudioRung.Kbps96, AudioRung.Kbps128, AudioRung.Kbps192]
                : audioRungs,
            VideoRungs = videoRungs.Length == 0 && isVideo ? [VideoRung.P360, VideoRung.P1080] : videoRungs,
            CreatedAt = DateTime.UtcNow,
            UserId = userId
        };

        await unitOfWork.InTransactionAsync(async () =>
        {
            await unitOfWork.Jobs.AddAsync(job, ct);
            await unitOfWork.TranspilationJobs.AddAsync(transpilation, ct);

            // Job.Id is the canonical id published to the queue - it's what the worker
            // claims and reports status against.
            await EnqueueAsync(job.Id, ct);
        }, ct);

        LogJobCreated(logger, transpilation.Id, versionId);

        transpilation.Job = job; // set so ToDto() below doesn't need a reload
        return transpilation.ToDto();
    }

    public async Task<PaginatedResult<TranspilationJobWithDetailsDto>> GetWithDetailsAsync(TranspilationJobQuery query,
        CancellationToken ct = default)
    {
        return await unitOfWork.TranspilationJobs.GetWithDetailsAsync(query, ct);
    }

    /// <inheritdoc/>
    // Called by users to drive state machine transitions. jobId here is TranspilationJob.Id.
    public async Task UpdateStatusAsync(
        Guid jobId,
        Guid userId,
        JobStatus targetStatus,
        AudioRung[]? audioRungs = null,
        VideoRung[]? videoRungs = null,
        CancellationToken ct = default)
    {
        var transpilation = await unitOfWork.TranspilationJobs.FirstOrDefaultAsync(
                                j => j.Id == jobId && j.UserId == userId, ct)
                            ?? throw new TranspilationJobNotFoundException(jobId);

        if (!AllowedTransitions.TryGetValue(transpilation.Job.Status, out var allowed) ||
            !allowed.Contains(targetStatus))
            throw new InvalidTranspilationTransitionException(transpilation.Job.Status, targetStatus, jobId);

        if (targetStatus == JobStatus.Queued)
        {
            EnsureTranspilationAvailable();
            MessageBrokerUnavailableException.ThrowIfDisabled(brokerStatus);

            if (audioRungs is not null) transpilation.AudioRungs = audioRungs;
            if (videoRungs is not null) transpilation.VideoRungs = videoRungs;

            await RequeueAsync(transpilation, audioRungs, videoRungs, ct);

            LogJobRequeued(logger, jobId);
            return;
        }

        if (targetStatus == JobStatus.CancellationRequested)
        {
            await unitOfWork.Jobs.UpdateStatusAsync(transpilation.JobId, JobStatus.CancellationRequested, ct: ct);
            LogJobCancellationRequested(logger, jobId);
            return;
        }

        await unitOfWork.Jobs.UpdateStatusAsync(transpilation.JobId, targetStatus, ct: ct);
        LogJobStatusUpdated(logger, jobId, targetStatus);
    }

    private Task RequeueAsync(
        TranspilationJob transpilation, AudioRung[]? audioRungs, VideoRung[]? videoRungs, CancellationToken ct)
        => unitOfWork.InTransactionAsync(async () =>
        {
            // The transition check ran on a status read that can be stale. Claiming the requeue
            // atomically keeps a worker that picked the job up since from rendering it twice.
            if (!await unitOfWork.Jobs.TryRequeueFinishedAsync(transpilation.JobId, ct))
            {
                var current = await unitOfWork.Jobs.GetStatusAsync(transpilation.JobId, ct);
                throw new InvalidTranspilationTransitionException(current, JobStatus.Queued, transpilation.Id);
            }

            await unitOfWork.TranspilationJobs.UpdateDetailsAsync(
                transpilation.Id, audioRungs: audioRungs, videoRungs: videoRungs, ct: ct);

            await EnqueueAsync(transpilation.JobId, ct);
        }, ct);

    private Task EnqueueAsync(Guid jobId, CancellationToken ct)
        => outbox.EnqueueJobAsync(TranspilationRoutingKey, jobId, ct);

    private void EnsureTranspilationAvailable()
    {
        if (!_capabilities.AdaptiveStreaming)
            throw new CapabilityUnavailableException("Adaptive streaming");
    }
}