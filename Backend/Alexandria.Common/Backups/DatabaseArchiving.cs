namespace Alexandria.Common.Backups;

/// <summary>
/// Whether the database hands its changes to the backups, as Postgres counts it right now.
/// </summary>
public sealed record DatabaseArchiving
{
    /// <summary>On once regular backups are set up; changes are only kept for restores while it is.</summary>
    public required bool Enabled { get; init; }

    public DateTimeOffset? LastArchivedAt { get; init; }

    public DateTimeOffset? LastFailedAt { get; init; }

    /// <summary>
    /// The last attempt failed. Postgres retries the same change file until it goes through, so
    /// nothing after it reaches the backups meanwhile.
    /// </summary>
    public bool Failing => LastFailedAt is { } failed && (LastArchivedAt is not { } archived || failed > archived);
}
