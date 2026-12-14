namespace Alexandria.Common.Settings.Values;

public class BehaviorSettingsValue
{
    public bool SkipDeleteConfirmation { get; set; } = false;
    public ToastLevel ToastLevel { get; set; } = ToastLevel.All;

    /// <summary>
    /// When <c>false</c> (default), an auto-tag re-run keeps the higher confidence already
    /// stored even if the model now scores the same tag lower. When <c>true</c>, the latest
    /// (possibly lower) verdict is taken. Never affects user-removed tags.
    /// </summary>
    public bool AllowAutoTagRegression { get; set; } = false;

    /// <summary>
    /// When <c>false</c> (default), the automated media pipeline never overwrites a
    /// non-empty descriptive metadata field (Title, Artist, Album, Year, Genre), so user
    /// corrections survive re-runs. When <c>true</c>, incoming automated output always wins.
    /// Technical fields (duration, codecs, dimensions) are never gated.
    /// </summary>
    public bool AllowAutomaticMetadataOverwrite { get; set; } = false;

    public const int MinAutoPlaylistTracks = 1;
    public const int MaxAutoPlaylistTracks = 100;

    /// <summary>
    /// Fewest tracks a tag or genre auto-playlist needs (default 10). Vocabulary-driven
    /// kinds explode into singletons without it. Like the artist and album minimums, it
    /// gates creation by streamable tracks. An auto-playlist the user never changed is
    /// removed once its tracks, counting those still waiting for a transcode, fall below it.
    /// </summary>
    public int AutoPlaylistMinTracks { get; set; } = 10;

    /// <summary>
    /// Fewest tracks an artist auto-playlist needs (default 2). Tags credit every guest
    /// and composer, so most artists in a library have a single track.
    /// </summary>
    public int AutoPlaylistMinArtistTracks { get; set; } = 2;

    /// <summary>
    /// Fewest tracks an album auto-playlist needs (default 2). Badly tagged files often
    /// carry an album title of their own, which would turn every one into an album.
    /// </summary>
    public int AutoPlaylistMinAlbumTracks { get; set; } = 2;
}