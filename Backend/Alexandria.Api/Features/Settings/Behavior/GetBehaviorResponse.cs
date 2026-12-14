using Alexandria.Common.Settings.Values;

namespace Alexandria.Api.Features.Settings.Behavior;

public class GetBehaviorResponse
{
    public bool SkipDeleteConfirmation { get; set; }
    public ToastLevel ToastLevel { get; set; }
    public bool AllowAutoTagRegression { get; set; }
    public bool AllowAutomaticMetadataOverwrite { get; set; }
    public int AutoPlaylistMinTracks { get; set; }
    public int AutoPlaylistMinArtistTracks { get; set; }
    public int AutoPlaylistMinAlbumTracks { get; set; }
}