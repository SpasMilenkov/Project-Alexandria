namespace Alexandria.Common.Playlists;

public static class PlaylistLimits
{
    /// <summary>
    /// Songs one request can put on a playlist. Each becomes an inserted row, so this has to stay
    /// bounded.
    /// </summary>
    public const int MaxSongsPerRequest = 500;
}
