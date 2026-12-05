using Alexandria.Common.Repositories;
using Alexandria.Common.Services;
using Alexandria.Data.Models.Enumerators;
using Alexandria.Dto.PlaylistStats;
using Alexandria.Dto.Stats;

namespace Alexandria.Services.Monitoring;

public class PlaylistStatsService(IJobRepository jobRepository) : IPlaylistStatsService
{
    // Playlist runs are binary (Ready/Failed, never Partial). Rows are
    // filtered by job type in the query; duration and bucket math stays in
    // memory per the repository guidance.
    private static readonly JobStatus[] TerminalStatuses =
    [
        JobStatus.Ready,
        JobStatus.Failed,
    ];

    public const int DefaultDurationWindowDays = 30;

    public async Task<PlaylistOverviewResponse> GetOverviewAsync(int durationWindowDays,
        CancellationToken ct)
    {
        var to = DateTime.UtcNow;
        var from = to.AddDays(-durationWindowDays);

        var statusCounts = await jobRepository.GetStatusCountsAsync(JobType.PlaylistSync, ct);
        var window = await jobRepository.GetTimingsTouchingWindowAsync([JobType.PlaylistSync], from, to, ct);

        return new PlaylistOverviewResponse(statusCounts, StatsMath.Duration(window, TerminalStatuses));
    }

    public async Task<PlaylistTrendResponse> GetTrendAsync(DateTime fromUtc, DateTime toUtc,
        StatsBucket bucket, CancellationToken ct)
    {
        var runs = await jobRepository.GetTimingsTouchingWindowAsync([JobType.PlaylistSync], fromUtc, toUtc, ct);

        var failureRate = StatsMath.FailureRate(runs, TerminalStatuses, fromUtc, toUtc, bucket);
        var volume = StatsMath.Volume(runs.Select(j => j.CreatedAt), fromUtc, toUtc, bucket);

        return new PlaylistTrendResponse(fromUtc, toUtc, bucket, failureRate, volume);
    }
}
