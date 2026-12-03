namespace Alexandria.Common.Settings.Values;

public class NotesSettingsValue
{
    /// <summary>
    /// Where files uploaded from the note editor go. Null means the default, an "Attachments"
    /// folder inside Notes. A folder that has since been trashed or deleted falls back to it too.
    /// </summary>
    public Guid? AttachmentsFolderId { get; set; }
}
