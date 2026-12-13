using Builder.Backups.PgBackRest.Models;

namespace Builder.Backups.Models;

// What `--backup database` was asked for. Anything left out is null.
public sealed record BackupRequest
{
    public string? Project { get; init; }
    public string? Name { get; init; }
    public string? Folder { get; init; }

    // A regular backup with pgBackRest instead of a dump.
    public BackupKind? Kind { get; init; }

    // A regular backup whose kind follows the weekly full rule, for the schedule.
    public bool Automatic { get; init; }

    // A test restore of the regular backups instead of a backup.
    public bool TestRestore { get; init; }
}
