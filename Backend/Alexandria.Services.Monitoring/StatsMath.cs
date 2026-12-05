using Alexandria.Data.Models.Enumerators;
using Alexandria.Dto.Stats;

namespace Alexandria.Services.Monitoring;

/// <summary>
/// Bucketing, failure-rate and duration math for the admin stats. It runs in memory over rows the
/// repositories narrowed to the job types and to jobs created or completed in the window, so each
/// series keeps only the rows whose own timestamp is inside it, and each caller decides what counts
/// as a terminal outcome.
/// </summary>
public static class StatsMath
{
    public static DateTime BucketStart(DateTime timestamp, StatsBucket bucket)
    {
        if (bucket == StatsBucket.Day)
            return new DateTime(timestamp.Year, timestamp.Month, timestamp.Day, 0, 0, 0, DateTimeKind.Utc);

        return new DateTime(timestamp.Year, timestamp.Month, timestamp.Day, timestamp.Hour, 0, 0,
            DateTimeKind.Utc);
    }

    /// <summary>
    /// Jobs that finished inside [fromUtc, toUtc), per bucket of their completion time, with how
    /// many of them failed.
    /// </summary>
    public static List<JobRatePoint> FailureRate(IEnumerable<JobTimingRow> jobs,
        IReadOnlyCollection<JobStatus> terminalStatuses, DateTime fromUtc, DateTime toUtc, StatsBucket bucket)
    {
        return jobs
            .Where(j => terminalStatuses.Contains(j.Status) && j.CompletedAt >= fromUtc && j.CompletedAt < toUtc)
            .GroupBy(j => BucketStart(j.CompletedAt!.Value, bucket))
            .OrderBy(g => g.Key)
            .Select(g => new JobRatePoint(g.Key, g.Count(), g.Count(j => j.Status == JobStatus.Failed)))
            .ToList();
    }

    /// <summary>How many items were created in each bucket of [fromUtc, toUtc).</summary>
    public static List<JobVolumePoint> Volume(IEnumerable<DateTime> createdAt, DateTime fromUtc, DateTime toUtc,
        StatsBucket bucket)
    {
        return createdAt
            .Where(at => at >= fromUtc && at < toUtc)
            .GroupBy(at => BucketStart(at, bucket))
            .OrderBy(g => g.Key)
            .Select(g => new JobVolumePoint(g.Key, g.Count()))
            .ToList();
    }

    /// <summary>Run times of the finished jobs, or null when none has both timestamps.</summary>
    public static JobDurationStats? Duration(IEnumerable<JobTimingRow> jobs,
        IReadOnlyCollection<JobStatus> terminalStatuses)
    {
        var durationsMinutes = jobs
            .Where(j => terminalStatuses.Contains(j.Status) && j.StartedAt != null && j.CompletedAt != null)
            .Select(j => (j.CompletedAt!.Value - j.StartedAt!.Value).TotalMinutes)
            .Where(minutes => minutes >= 0)
            .OrderBy(minutes => minutes)
            .ToList();

        if (durationsMinutes.Count == 0)
            return null;

        return new JobDurationStats(
            AvgMinutes: Math.Round(durationsMinutes.Average(), 2),
            P50Minutes: Math.Round(Percentile(durationsMinutes, 0.5), 2),
            P90Minutes: Math.Round(Percentile(durationsMinutes, 0.9), 2),
            SampleCount: durationsMinutes.Count);
    }

    // Nearest-rank: the smallest value with at least the given share of samples at or below it.
    private static double Percentile(List<double> sortedAscending, double percentile)
    {
        var index = (int)Math.Ceiling(percentile * sortedAscending.Count) - 1;

        return sortedAscending[Math.Max(index, 0)];
    }
}
