namespace Builder.Backups.PgBackRest.Models;

// The backups one run made, one for each repository.
public sealed record RegularBackupResult
{
    public required IReadOnlyList<RepositoryBackup> Backups { get; init; }
}
