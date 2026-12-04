using Alexandria.Api.Features.Auth.Extensions;
using Alexandria.Common.Services;
using Alexandria.Dto.Directories;
using FastEndpoints;

namespace Alexandria.Api.Features.Notes.EnsureAttachmentsFolder;

/// <summary>
/// The folder files uploaded from the note editor go to. A POST because the first call can
/// create it, along with the Notes folder.
/// </summary>
internal sealed class EnsureAttachmentsFolderEndpoint(INoteService noteService)
    : EndpointWithoutRequest<DirectorySummaryDto>
{
    public override void Configure()
    {
        Post("/notes/attachments-folder");
        Policies(Common.Auth.Policies.RequireUser);

        Summary(s =>
        {
            s.Summary = "Get the note uploads folder, creating it when needed";
            s.Description = "The folder chosen in the notes settings while it exists and isn't in the "
                            + "trash. Otherwise an \"Attachments\" folder inside Notes, adopted or "
                            + "created, which the settings then point at.";
            s.Responses[200] = "The folder to upload into";
        });
    }

    public override async Task HandleAsync(CancellationToken ct)
    {
        var folder = await noteService.EnsureAttachmentsFolderAsync(User.GetUserId(), ct);

        await Send.OkAsync(folder, ct);
    }
}
