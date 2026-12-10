using Builder.Backups.Models;

namespace Builder.Restores.Services;

// Where the backup comes from: a dump folder's manifest and archive, or the backup container.
internal sealed record RestoreSource
{
    public BackupManifest? Manifest { get; init; }
    public string? Archive { get; init; }
    public string? Container { get; init; }
}
