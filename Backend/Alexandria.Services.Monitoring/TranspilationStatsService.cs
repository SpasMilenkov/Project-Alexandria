using Alexandria.Common.Repositories;
using Alexandria.Common.Services;
using Alexandria.Data.Models.Enumerators;
using Alexandria.Dto.Stats;
using Alexandria.Dto.TranspilationStats;

namespace Alexandria.Services.Monitoring;

public class TranspilationStatsService(
    ITranspilationJobRepository transpilationRepository,
    IJobRepository jobRepository)
    : ITranspilationStatsService
{
    // Terminal = the job finished with an outcome; Cancelled is a user decision,
    // not a system outcome, so it stays out of the rate denominator entirely.
    private static readonly JobStatus[] TerminalStatuses =
    [
        JobStatus.Ready,
        JobStatus.Partial,
        JobStatus.Failed,
    ];

    public const int DefaultDurationWindowDays = 30;

    public async Task<TranspilationOverviewResponse> GetOverviewAsync(int durationWindowDays,
        CancellationToken ct)
    {
        var to = DateTime.UtcNow;
        var from = to.AddDays(-durationWindowDays);

        var statusCounts = await jobRepository.GetStatusCountsAsync(JobType.Transpilation, ct);
        var window = await jobRepository.GetJobsTouchingWindowAsync(from, to, ct, JobType.Transpilation);

        return new TranspilationOverviewResponse(statusCounts, StatsMath.Duration(window, TerminalStatuses));
    }

    public async Task<TranspilationTrendResponse> GetTrendAsync(DateTime fromUtc, DateTime toUtc,
        StatsBucket bucket, CancellationToken ct)
    {
        var transpilations = await transpilationRepository.GetJobsTouchingWindowAsync(fromUtc, toUtc, ct);

        var failureRate = StatsMath.FailureRate(transpilations.Select(t => t.Job), TerminalStatuses, bucket);
        var volume = StatsMath.Volume(transpilations.Select(t => t.CreatedAt), bucket);

        return new TranspilationTrendResponse(fromUtc, toUtc, bucket, failureRate, volume);
    }
}
