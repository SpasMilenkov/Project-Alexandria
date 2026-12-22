namespace Alexandria.Dto.Files.Streaming;

/// <summary>
/// How many tracks the music library lists and the bytes of their current versions'
/// originals, which is what downloading all of them would take.
/// </summary>
public sealed record MusicLibrarySize
{
    public required int TrackCount { get; init; }
    public required long TotalBytes { get; init; }
}
