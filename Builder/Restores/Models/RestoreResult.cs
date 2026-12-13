namespace Builder.Restores.Models;

public sealed record RestoreResult
{
    // The database as it was right before the restore.
    public required string KeptVolume { get; init; }
    public required int Tables { get; init; }
    public required long Rows { get; init; }
    public required IReadOnlyList<string> Warnings { get; init; }
}
