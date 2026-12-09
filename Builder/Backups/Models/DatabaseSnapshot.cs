namespace Builder.Backups.Models;

// What the database held at the moment the dump describes.
public sealed record DatabaseSnapshot
{
    public required string PostgresVersion { get; init; }
    public string? LatestMigration { get; init; }
    public required IReadOnlyDictionary<string, long> Tables { get; init; }
}
