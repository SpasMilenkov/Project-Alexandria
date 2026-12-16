namespace Alexandria.Dto.Files.Streaming.Playlist;

/// <summary>
/// One audio file of a selection with its playable transcodes, which is empty for a song that
/// can't be streamed yet.
/// </summary>
public sealed record PlaylistSongRow
{
    public required Guid FileId { get; init; }
    public required string FileName { get; init; }
    public Guid? DirectoryId { get; init; }
    public Guid? CurrentVersionId { get; init; }
    public required IReadOnlyList<PlaylistJobCandidate> Transcodes { get; init; }
}
