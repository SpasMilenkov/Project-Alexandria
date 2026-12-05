namespace Alexandria.Dto.Stats;

/// <summary>Run time of finished jobs, from start to completion.</summary>
public sealed record JobDurationStats(
    double AvgMinutes,
    double P50Minutes,
    double P90Minutes,
    long SampleCount);
