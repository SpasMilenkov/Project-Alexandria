namespace Builder.Backups.PgBackRest.Models;

// The backups one run made, one for each repository.
public sealed record RegularBackupResult
{
    public required IReadOnlyList<RepositoryBackup> Backups { get; init; }

    // What went wrong around the backup without failing it, such as the admin page not being told.
    public IReadOnlyList<string> Warnings { get; init; } = [];
}
