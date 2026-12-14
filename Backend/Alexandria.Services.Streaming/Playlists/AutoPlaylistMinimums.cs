using Alexandria.Data.Models.Enumerators;

namespace Alexandria.Services.Streaming.Playlists;

/// <summary>
/// Fewest tracks each kind of auto-playlist needs, from the owner's settings. Parent genres
/// and decades are coarse enough never to break into singletons, so they need one.
/// </summary>
internal sealed class AutoPlaylistMinimums
{
    public required int Artist { get; init; }
    public required int Album { get; init; }
    public required int TagOrGenre { get; init; }

    public int For(AutoGroupKind kind)
    {
        return kind switch
        {
            AutoGroupKind.Artist => Artist,
            AutoGroupKind.Album => Album,
            AutoGroupKind.Tag or AutoGroupKind.Genre => TagOrGenre,
            _ => 1,
        };
    }
}
