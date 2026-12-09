namespace Builder.Backups.Models;

public sealed record BackupManifest
{
    public const int CurrentFormat = 1;

    public int Format { get; init; } = CurrentFormat;
    public string? Name { get; init; }
    public required string Project { get; init; }
    public required DateTimeOffset CreatedAt { get; init; }
    public required string BuilderVersion { get; init; }
    public required string PostgresVersion { get; init; }
    public string? LatestMigration { get; init; }

    // Rows per table, which a restore is checked against.
    public required IReadOnlyDictionary<string, long> Tables { get; init; }
}
