namespace Alexandria.Dto.Files.Streaming.Playlist;

/// <summary>A file and the transcode a playlist plays it from.</summary>
public sealed record PlaylistSong
{
    public required Guid FileId { get; init; }
    public required Guid TranspilationJobId { get; init; }
}
