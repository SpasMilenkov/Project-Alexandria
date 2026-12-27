namespace Alexandria.Dto.Files.Streaming.Playlist;

public record PlaylistItemDto
{
    public Guid Id { get; init; }
    public int Position { get; init; }
    public Guid TranspilationJobId { get; init; }
    public Guid FileId { get; init; }
    public string FileName { get; init; } = null!;
    public string MimeType { get; init; } = null!;
    public string? Title { get; init; }
    public string? Artist { get; init; }
    public string? Album { get; init; }
    public double? Duration { get; init; }
    public string? SegmentPrefix { get; init; }

    /// <summary>The song is listed but can't be played until its file is restored.</summary>
    public bool IsInTrash { get; init; }

    public IReadOnlyList<StreamingRepresentationDto> Representations { get; init; } = [];
    public DateTime CreatedAt { get; init; }
}