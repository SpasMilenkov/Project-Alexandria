namespace Builder.Backups.PgBackRest.Models;

// What a test restore's copy reached once it accepted writes.
public sealed record RestoredCopy
{
    // The change file holding the last change it replayed, without its timeline.
    public required string ReplayedThrough { get; init; }

    // The newest migration it holds, or null when it has none.
    public string? Migration { get; init; }
}
