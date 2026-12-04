using Alexandria.Data.Models.Enumerators;
using Alexandria.Dto.Stats;
using Alexandria.Dto.TranspilationStats;

namespace Alexandria.Dto.PreviewsStats;

public sealed record PreviewKindTotals(PreviewKind Kind, long Count, long TotalSizeBytes);

public sealed record PreviewsOverviewResponse(IReadOnlyList<PreviewKindTotals> ByKind);

// Kind columns are explicit (Thumbnail/Preview) — the only two kinds that exist.
public sealed record PreviewVolumePoint(
    DateTime BucketStart,
    int Thumbnails,
    int Previews);

public sealed record PreviewVolumeResponse(
    DateTime From,
    DateTime To,
    StatsBucket Bucket,
    IReadOnlyList<PreviewVolumePoint> Points);

public sealed record PreviewJobOverviewResponse(
    IReadOnlyList<JobStatusCount> StatusCounts,
    JobDurationStats? Duration);

public sealed record PreviewJobTrendResponse(
    DateTime From,
    DateTime To,
    StatsBucket Bucket,
    IReadOnlyList<JobRatePoint> FailureRate,
    IReadOnlyList<JobVolumePoint> Volume);