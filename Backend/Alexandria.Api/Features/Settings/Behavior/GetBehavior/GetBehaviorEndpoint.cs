using Alexandria.Api.Features.Auth.Extensions;
using Alexandria.Common.Services;
using FastEndpoints;

namespace Alexandria.Api.Features.Settings.Behavior.GetBehavior;

public class GetBehaviorEndpoint : EndpointWithoutRequest<GetBehaviorResponse>
{
    public IUserSettingsService SettingsService { get; set; } = default!;

    public override void Configure()
    {
        Get("/settings/behavior");
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var userId = User.GetUserId();
        var settings = await SettingsService.GetBehaviorAsync(userId, ct);

        await Send.OkAsync(new GetBehaviorResponse
        {
            SkipDeleteConfirmation = settings.SkipDeleteConfirmation,
            ToastLevel = settings.ToastLevel,
            AllowAutoTagRegression = settings.AllowAutoTagRegression,
            AllowAutomaticMetadataOverwrite = settings.AllowAutomaticMetadataOverwrite,
            AutoPlaylistMinTracks = settings.AutoPlaylistMinTracks,
            AutoPlaylistMinArtistTracks = settings.AutoPlaylistMinArtistTracks,
            AutoPlaylistMinAlbumTracks = settings.AutoPlaylistMinAlbumTracks,
        }, ct);
    }
}