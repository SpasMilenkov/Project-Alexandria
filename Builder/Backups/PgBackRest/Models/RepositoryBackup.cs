namespace Builder.Backups.PgBackRest.Models;

// One backup as pgBackRest lists it.
public sealed record RepositoryBackup
{
    public required string Label { get; init; }
    public required BackupKind Kind { get; init; }
    public required BackupRepository Repository { get; init; }
    public required DateTimeOffset StartedAt { get; init; }
    public required DateTimeOffset FinishedAt { get; init; }

    // What this backup added to the repository, compressed and encrypted.
    public required long StoredBytes { get; init; }
    public required long DatabaseBytes { get; init; }

    // The newest migration the database had, when the Builder made the backup.
    public string? Migration { get; init; }
}
