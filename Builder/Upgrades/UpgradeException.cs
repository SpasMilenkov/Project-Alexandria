using Builder.Backups;

namespace Builder.Upgrades;

// An upgrade that did not finish, with a message that says what state the database was left in.
public sealed class UpgradeException(string message) : Exception(message)
{
    public static bool Explains(Exception error) => error is UpgradeException || BackupException.Explains(error);
}
