using Alexandria.Api.Features.Auth.Extensions;
using Alexandria.Common.Services;
using FastEndpoints;

namespace Alexandria.Api.Features.Settings.Notes.GetNotesSettings;

public class GetNotesSettingsEndpoint(IUserSettingsService settingsService)
    : EndpointWithoutRequest<GetNotesSettingsResponse>
{
    public override void Configure()
    {
        Get("/settings/notes");
        
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var settings = await settingsService.GetNotesAsync(User.GetUserId(), ct);

        await Send.OkAsync(new GetNotesSettingsResponse
        {
            AttachmentsFolderId = settings.AttachmentsFolderId
        }, ct);
    }
}
