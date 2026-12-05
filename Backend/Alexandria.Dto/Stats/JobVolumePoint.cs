namespace Alexandria.Dto.Stats;

/// <summary>Jobs created in one bucket, whatever their outcome.</summary>
public sealed record JobVolumePoint(DateTime BucketStart, int Count);
