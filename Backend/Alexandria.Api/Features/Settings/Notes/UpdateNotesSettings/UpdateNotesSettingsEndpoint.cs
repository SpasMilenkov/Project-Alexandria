using Alexandria.Api.Features.Auth.Extensions;
using Alexandria.Common.Services;
using Alexandria.Common.Settings.Values;
using FastEndpoints;

namespace Alexandria.Api.Features.Settings.Notes.UpdateNotesSettings;

public class UpdateNotesSettingsRequest
{
    /// <summary>A folder of the user's that isn't in the trash, or null for the default.</summary>
    public Guid? AttachmentsFolderId { get; set; }
}

public class UpdateNotesSettingsEndpoint(IUserSettingsService settingsService)
    : Endpoint<UpdateNotesSettingsRequest, GetNotesSettingsResponse>
{
    public override void Configure()
    {
        Put("/settings/notes");

        Summary(s =>
        {
            s.Summary = "Update notes settings";
            s.Responses[200] = "Saved settings";
            s.Responses[404] = "The chosen folder doesn't exist, isn't the user's, or is in the trash";
        });
    }

    public override async Task HandleAsync(UpdateNotesSettingsRequest req, CancellationToken ct)
    {
        var userId = User.GetUserId();

        await settingsService.SetNotesAsync(userId, new NotesSettingsValue
        {
            AttachmentsFolderId = req.AttachmentsFolderId
        }, userId, ct);

        var saved = await settingsService.GetNotesAsync(userId, ct);

        await Send.OkAsync(new GetNotesSettingsResponse
        {
            AttachmentsFolderId = saved.AttachmentsFolderId
        }, ct);
    }
}
