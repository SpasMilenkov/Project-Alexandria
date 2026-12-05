using Alexandria.Dto.Stats;
using Alexandria.Dto.TranspilationStats;

namespace Alexandria.Dto.PlaylistStats;

public sealed record PlaylistOverviewResponse(
    IReadOnlyList<JobStatusCount> StatusCounts,
    JobDurationStats? Duration);

public sealed record PlaylistTrendResponse(
    DateTime From,
    DateTime To,
    StatsBucket Bucket,
    IReadOnlyList<JobRatePoint> FailureRate,
    IReadOnlyList<JobVolumePoint> Volume);
