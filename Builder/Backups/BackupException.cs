namespace Builder.Backups;

// A backup that could not be made, with a message written for the person who asked for it.
public sealed class BackupException(string message) : Exception(message)
{
    // Disk and permission problems already carry a readable message of their own.
    public static bool Explains(Exception error) =>
        error is BackupException or IOException or UnauthorizedAccessException;
}
