namespace Alexandria.Api.Features.Settings.Notes;

public class GetNotesSettingsResponse
{
    /// <summary>The chosen uploads folder, or null for the default "Notes/Attachments".</summary>
    public Guid? AttachmentsFolderId { get; set; }
}
