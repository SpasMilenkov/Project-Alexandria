using Alexandria.Common.Repositories;
using Alexandria.Common.Services;
using Alexandria.Data.Models.Enumerators;
using Alexandria.Dto.PreviewsStats;
using Alexandria.Dto.Stats;
using Alexandria.Dto.TranspilationStats;

namespace Alexandria.Services.Monitoring;

public class PreviewStatsService(
    IPreviewRepository previewRepository,
    IJobRepository jobRepository) : IPreviewStatsService
{
    private static readonly JobType[] PreviewJobTypes = [JobType.MediaPreview, JobType.DocumentPreview];

    // Terminal = the job finished with an outcome; Cancelled is a user decision,
    // not a system outcome, so it stays out of the rate denominator entirely.
    private static readonly JobStatus[] TerminalStatuses =
    [
        JobStatus.Ready,
        JobStatus.Partial,
        JobStatus.Failed,
    ];

    public const int DefaultDurationWindowDays = 30;

    public async Task<PreviewsOverviewResponse> GetOverviewAsync(CancellationToken ct) =>
        new(await previewRepository.GetKindTotalsAsync(ct));

    public async Task<PreviewVolumeResponse> GetVolumeAsync(DateTime fromUtc, DateTime toUtc,
        StatsBucket bucket, CancellationToken ct)
    {
        var previews = await previewRepository.GetCreatedBetweenAsync(fromUtc, toUtc, ct);

        var points = previews
            .GroupBy(p => StatsMath.BucketStart(p.CreatedAt, bucket))
            .OrderBy(g => g.Key)
            .Select(g => new PreviewVolumePoint(
                g.Key,
                g.Count(p => p.Kind == PreviewKind.Thumbnail),
                g.Count(p => p.Kind == PreviewKind.Preview)))
            .ToList();

        return new PreviewVolumeResponse(fromUtc, toUtc, bucket, points);
    }

    public async Task<PreviewJobOverviewResponse> GetJobOverviewAsync(
        JobType? type, int durationWindowDays, CancellationToken ct)
    {
        var to = DateTime.UtcNow;
        var from = to.AddDays(-durationWindowDays);

        var types = type.HasValue ? [type.Value] : PreviewJobTypes;
        var counts = new List<JobStatusCount>();
        foreach (var jobType in types)
            counts.AddRange(await jobRepository.GetStatusCountsAsync(jobType, ct));

        var window = (await jobRepository.GetJobsTouchingWindowAsync(from, to, ct))
            .Where(j => types.Contains(j.Type))
            .ToList();

        counts = counts
            .GroupBy(c => c.Status)
            .Select(g => new JobStatusCount(g.Key, g.Sum(c => c.Count)))
            .ToList();

        return new PreviewJobOverviewResponse(counts, StatsMath.Duration(window, TerminalStatuses));
    }

    public async Task<PreviewJobTrendResponse> GetJobTrendAsync(
        JobType? type, DateTime fromUtc, DateTime toUtc,
        StatsBucket bucket, CancellationToken ct)
    {
        var types = type.HasValue ? [type.Value] : PreviewJobTypes;
        var jobs = (await jobRepository.GetJobsTouchingWindowAsync(fromUtc, toUtc, ct))
            .Where(j => types.Contains(j.Type))
            .ToList();

        var failureRate = StatsMath.FailureRate(jobs, TerminalStatuses, bucket);
        var volume = StatsMath.Volume(jobs.Select(j => j.CreatedAt), bucket);

        return new PreviewJobTrendResponse(fromUtc, toUtc, bucket, failureRate, volume);
    }
}