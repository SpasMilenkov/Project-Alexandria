using Builder.Backups;

namespace Builder.Restores;

// A restore that did not finish, with a message that says what state the database was left in.
public sealed class RestoreException(string message) : Exception(message)
{
    // The backup is in place and only what came after failed, so nothing may be undone.
    public bool Restored { get; init; }

    public static bool Explains(Exception error) => error is RestoreException || BackupException.Explains(error);
}
