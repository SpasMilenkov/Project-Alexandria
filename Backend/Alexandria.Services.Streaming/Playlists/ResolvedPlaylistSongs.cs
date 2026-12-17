using Alexandria.Dto.Files.Streaming.Playlist;

namespace Alexandria.Services.Streaming.Playlists;

/// <summary>The playable songs of a selection, in playlist order.</summary>
internal sealed record ResolvedPlaylistSongs
{
    public required IReadOnlyList<PlaylistSong> Songs { get; init; }

    /// <summary>Songs left out because no version of them has finished transcoding.</summary>
    public required int NotReadyCount { get; init; }
}
