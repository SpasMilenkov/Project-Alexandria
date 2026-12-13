namespace Builder.Restores.Models;

// What connecting to a lost machine's bucket found, and what abandoning the recovery has to undo.
public sealed record RecoveryConnection
{
    public required IReadOnlyList<string> Stanzas { get; init; }
    public required bool AddedRepository { get; init; }
}
