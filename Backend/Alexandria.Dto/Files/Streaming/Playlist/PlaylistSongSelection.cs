namespace Alexandria.Dto.Files.Streaming.Playlist;

/// <summary>
/// Files and folders a user picked for a playlist. Folders stand for every song below them,
/// subfolders included.
/// </summary>
public sealed record PlaylistSongSelection
{
    public required IReadOnlyCollection<Guid> FileIds { get; init; }
    public required IReadOnlyCollection<Guid> DirectoryIds { get; init; }

    public bool IsEmpty => FileIds.Count == 0 && DirectoryIds.Count == 0;
}
