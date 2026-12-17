namespace Alexandria.Dto.Files.Streaming.Playlist;

public sealed record CreatedPlaylistDto
{
    public required PlaylistDto Playlist { get; init; }

    /// <summary>Selected songs left out because no version of them has finished transcoding.</summary>
    public required int NotReadyCount { get; init; }
}
