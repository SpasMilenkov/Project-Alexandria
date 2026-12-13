namespace Alexandria.Common.Config;

/// <summary>
/// Where the Builder reports on the database backups. Bind from the <c>"Backups"</c> section.
/// </summary>
public class BackupStatusConfig
{
    public const string SectionName = "Backups";

    /// <summary>
    /// The status file the Builder writes after every backup, in a folder mounted read-only. A
    /// relative path is read from the API's content root. Unset, the admin page can only tell
    /// whether the database archives its changes.
    /// </summary>
    public string? StatusFile { get; set; }
}
