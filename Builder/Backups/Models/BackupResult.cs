namespace Builder.Backups.Models;

public sealed record BackupResult
{
    public required string Folder { get; init; }
    public required long SizeBytes { get; init; }
    public required int Tables { get; init; }
    public required long Rows { get; init; }

    // Things about where the backup went that its owner should know.
    public required IReadOnlyList<string> Warnings { get; init; }
}
