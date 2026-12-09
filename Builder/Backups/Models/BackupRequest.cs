namespace Builder.Backups.Models;

// What `--backup database` was asked for. Anything left out is null.
public sealed record BackupRequest
{
    public string? Project { get; init; }
    public string? Name { get; init; }
    public string? Folder { get; init; }
}
