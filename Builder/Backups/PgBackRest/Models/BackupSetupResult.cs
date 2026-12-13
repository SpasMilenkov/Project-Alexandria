namespace Builder.Backups.PgBackRest.Models;

public sealed record BackupSetupResult
{
    public required string Stanza { get; init; }

    // The host folder that holds the local repository.
    public required string Folder { get; init; }
    public required IReadOnlyList<RepositoryBackup> FirstBackups { get; init; }
    public required IReadOnlyList<string> Warnings { get; init; }
}
