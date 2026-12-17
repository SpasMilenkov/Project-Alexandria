namespace Alexandria.Dto.Files.Streaming.Playlist;

public sealed record AddPlaylistSongsResult
{
    public required int AddedCount { get; init; }
    public required int AlreadyInPlaylistCount { get; init; }
    public required int NotReadyCount { get; init; }
}
