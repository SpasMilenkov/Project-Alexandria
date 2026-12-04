using Alexandria.Data.Models.Enumerators;
using Alexandria.Dto.Stats;

namespace Alexandria.Dto.TranspilationStats;

public sealed record JobStatusCount(JobStatus Status, int Count);

public sealed record TranspilationOverviewResponse(
    IReadOnlyList<JobStatusCount> StatusCounts,
    JobDurationStats? Duration);

public sealed record TranspilationTrendResponse(
    DateTime From,
    DateTime To,
    StatsBucket Bucket,
    IReadOnlyList<JobRatePoint> FailureRate,
    IReadOnlyList<JobVolumePoint> Volume);
