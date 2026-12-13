using Builder.Backups.Status;

namespace Builder.Backups;

// A backup that could not be made, with a message written for the person who asked for it.
public sealed class BackupException(string message) : Exception(message)
{
    // What the server is told, since the message itself may name paths and hosts.
    public BackupOutcome Outcome { get; init; } = BackupOutcome.Failed;

    // A test restore that could not try every copy, such as for lack of disk space, says nothing
    // about whether the backups restore, so it must not be reported as a failed test.
    public bool Inconclusive { get; init; }

    // Disk and permission problems already carry a readable message of their own.
    public static bool Explains(Exception error) =>
        error is BackupException or IOException or UnauthorizedAccessException;
}
