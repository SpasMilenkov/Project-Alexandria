using Alexandria.Api.Features.Auth.Extensions;
using Alexandria.Common.Services;
using FastEndpoints;

namespace Alexandria.Api.Features.Settings.Sidebar.GetSidebarSettings;

public class GetSidebarSettingsEndpoint(IUserSettingsService settingsService)
    : EndpointWithoutRequest<GetSidebarSettingsResponse>
{
    public override void Configure()
    {
        Get("/settings/sidebar");
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var settings = await settingsService.GetSidebarAsync(User.GetUserId(), ct);

        await Send.OkAsync(new GetSidebarSettingsResponse
        {
            PinnedPages = settings.PinnedPages
        }, ct);
    }
}
