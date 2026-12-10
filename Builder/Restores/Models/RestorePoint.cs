using Builder.Backups.PgBackRest.Models;

namespace Builder.Restores.Models;

// What to restore. Only the field that matches the kind is set.
public sealed record RestorePoint
{
    public required RestorePointKind Kind { get; init; }
    public string? Label { get; init; }
    public DateTimeOffset? Time { get; init; }
    public string? DumpFolder { get; init; }

    // Set when only one repository holds what is needed, such as the bucket on a new machine.
    public BackupRepository? Repository { get; init; }
}
