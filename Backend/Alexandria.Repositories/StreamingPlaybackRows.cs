namespace Alexandria.Repositories;

internal sealed class StreamingFileRow
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string MimeType { get; set; } = string.Empty;
    public long Size { get; set; }
    public bool IsStarred { get; set; }
    public Guid CurrentVersionId { get; set; }
    public DateTime? CoverUpdatedAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public double? Duration { get; set; }
    public string? Artist { get; set; }
    public string? Album { get; set; }
    public string? Title { get; set; }
    public string? Genre { get; set; }
    public string? Year { get; set; }
    public StreamingJobRow? Job { get; set; }
    public StreamingHistoryRow? History { get; set; }
}

internal sealed class StreamingHistoryRow
{
    public long PositionSeconds { get; set; }
    public bool HasFinished { get; set; }
    public DateTime LastAccessedAt { get; set; }
}

internal sealed class StreamingJobRow
{
    public Guid Id { get; set; }
    public Guid VersionId { get; set; }
    public bool IsVideo { get; set; }
    public string? SegmentPrefix { get; set; }
}

internal sealed class PlaylistStreamingRow
{
    public Guid ItemId { get; set; }
    public int Position { get; set; }
    public Guid FileId { get; set; }
    public string FileName { get; set; } = string.Empty;
    public string MimeType { get; set; } = string.Empty;
    public long Size { get; set; }
    public bool IsStarred { get; set; }
    public Guid CurrentVersionId { get; set; }
    public DateTime? CoverUpdatedAt { get; set; }
    public Guid PlaybackVersionId { get; set; }
    public DateTime CreatedAt { get; set; }
    public double? Duration { get; set; }
    public string? Artist { get; set; }
    public string? Album { get; set; }
    public string? Title { get; set; }
    public string? Genre { get; set; }
    public string? Year { get; set; }
    public Guid JobId { get; set; }
    public bool IsVideo { get; set; }
    public string? SegmentPrefix { get; set; }
    public StreamingHistoryRow? History { get; set; }
}

internal sealed class LibraryPlaybackRow
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string MimeType { get; set; } = string.Empty;
    public long Size { get; set; }
    public bool IsStarred { get; set; }
    public Guid CurrentVersionId { get; set; }
    public DateTime? CoverUpdatedAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public double? Duration { get; set; }
    public string? Artist { get; set; }
    public string? Album { get; set; }
    public string? Title { get; set; }
    public string? Genre { get; set; }
    public string? Year { get; set; }
    public List<Guid> LiveVersionIds { get; set; } = [];
    public StreamingHistoryRow? History { get; set; }
}

internal sealed record PlaylistAnchorKey(int Position, Guid ItemId);