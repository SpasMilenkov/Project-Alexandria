using Alexandria.Api.Features.Auth.Extensions;
using Alexandria.Common.Services;
using Alexandria.Common.Settings.Values;
using FastEndpoints;

namespace Alexandria.Api.Features.Settings.Behavior.UpdateBehavior;

public class UpdateBehaviorRequest
{
    public bool SkipDeleteConfirmation { get; set; }
    public ToastLevel ToastLevel { get; set; }
    public bool AllowAutoTagRegression { get; set; }
    public bool AllowAutomaticMetadataOverwrite { get; set; }
    public int AutoPlaylistMinTracks { get; set; }

    // Optional because clients that predate them send the whole object without them
    public int? AutoPlaylistMinArtistTracks { get; set; }
    public int? AutoPlaylistMinAlbumTracks { get; set; }
}

public class UpdateBehaviorEndpoint(IUserSettingsService settingsService)
    : Endpoint<UpdateBehaviorRequest, GetBehaviorResponse>
{
    public override void Configure()
    {
        Put("/settings/behavior");
    }

    public override async Task HandleAsync(UpdateBehaviorRequest req, CancellationToken ct)
    {
        var userId = User.GetUserId();
        var current = await settingsService.GetBehaviorAsync(userId, ct);

        await settingsService.SetBehaviorAsync(userId, new BehaviorSettingsValue
        {
            SkipDeleteConfirmation = req.SkipDeleteConfirmation,
            ToastLevel = req.ToastLevel,
            AllowAutoTagRegression = req.AllowAutoTagRegression,
            AllowAutomaticMetadataOverwrite = req.AllowAutomaticMetadataOverwrite,
            AutoPlaylistMinTracks = req.AutoPlaylistMinTracks,
            AutoPlaylistMinArtistTracks = req.AutoPlaylistMinArtistTracks ?? current.AutoPlaylistMinArtistTracks,
            AutoPlaylistMinAlbumTracks = req.AutoPlaylistMinAlbumTracks ?? current.AutoPlaylistMinAlbumTracks,
        }, userId, ct);

        var saved = await settingsService.GetBehaviorAsync(userId, ct);

        await Send.OkAsync(new GetBehaviorResponse
        {
            SkipDeleteConfirmation = saved.SkipDeleteConfirmation,
            ToastLevel = saved.ToastLevel,
            AllowAutoTagRegression = saved.AllowAutoTagRegression,
            AllowAutomaticMetadataOverwrite = saved.AllowAutomaticMetadataOverwrite,
            AutoPlaylistMinTracks = saved.AutoPlaylistMinTracks,
            AutoPlaylistMinArtistTracks = saved.AutoPlaylistMinArtistTracks,
            AutoPlaylistMinAlbumTracks = saved.AutoPlaylistMinAlbumTracks,
        }, ct);
    }
}