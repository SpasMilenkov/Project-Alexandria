using Builder.Backups;

namespace Builder.Updates;

// An update that did not finish, with a message that says which version runs now.
public sealed class UpdateException(string message) : Exception(message)
{
    public static bool Explains(Exception error) =>
        error is UpdateException or InvalidOperationException or FormatException or System.Text.Json.JsonException || BackupException.Explains(error);
}
