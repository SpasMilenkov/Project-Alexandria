using Builder.Backups.Models;
using Builder.Backups.PgBackRest.Models;

namespace Builder.Backups.PgBackRest.Services;

public interface IPgBackRestDocker
{
    // Null when the stack's Compose file has no backup container, so it cannot have regular backups.
    BackupStack? FindStack(AlexandriaDatabase database, CancellationToken cancellationToken);

    // Null when backups are not set up.
    BackupSettings? ReadSettings(BackupStack stack, CancellationToken cancellationToken);

    // Creates the backup container and its volumes when they are missing, and returns its ID.
    string StartBackupContainer(BackupStack stack, CancellationToken cancellationToken);

    // Builds the backup container's image again and replaces the container with one that has the
    // Compose file's current mounts. Returns its ID.
    string RecreateBackupContainer(BackupStack stack, CancellationToken cancellationToken);

    // The running backup container, or null.
    string? FindBackupContainer(BackupStack stack, CancellationToken cancellationToken);

    void RestartBackupContainer(string container, CancellationToken cancellationToken);

    // Hands a host folder to Postgres's user in the containers.
    void PrepareRepository(BackupStack stack, string folder, CancellationToken cancellationToken);

    // Replaces the volume's files with these, readable only by Postgres's user.
    void WriteFiles(BackupStack stack, string volume, IReadOnlyDictionary<string, string> files, CancellationToken cancellationToken);

    // Points the pgBackRest configuration in the volume at the stack's current data folder.
    void SetDataPath(BackupStack stack, string volume, CancellationToken cancellationToken);

    void RemoveFiles(BackupStack stack, string volume, CancellationToken cancellationToken);

    // Whether the running database archives its changes now, not after its next start.
    bool IsArchiving(string databaseContainer, CancellationToken cancellationToken);

    // Sets the archiving settings for the next start, or resets them when the stanza is null.
    void SetArchiving(string databaseContainer, string? stanza, CancellationToken cancellationToken);

    // Recreates the database container when its Compose file asks for other mounts, and returns the
    // ID of the container that runs afterwards.
    string RecreateDatabase(BackupStack stack, CancellationToken cancellationToken);

    void RestartDatabase(string databaseContainer, CancellationToken cancellationToken);

    // The size of the running database's change files.
    int ReadChangeFileMegabytes(string databaseContainer, CancellationToken cancellationToken);

    // Stops the database cleanly, makes its change files the size backups expect and starts it
    // again, which also applies settings waiting for a restart.
    void ShrinkChangeFiles(BackupStack stack, string databaseContainer, CancellationToken cancellationToken);

    // Restores the repository's latest point into a volume of its own and checks it. Nothing it
    // starts can write to the backups, and the volume is removed afterwards.
    RestoredCopy TestRestore(BackupStack stack, string backupContainer, string stanza, BackupRepository repository,
        CancellationToken cancellationToken);

    // True only when no repository held the stanza before, so it was created now.
    bool CreateStanza(string backupContainer, string stanza, CancellationToken cancellationToken);

    // Moves the stanza to the Postgres version that runs now, so new backups and changes are accepted.
    void UpgradeStanza(string backupContainer, string stanza, CancellationToken cancellationToken);

    // Fails unless a change in the database reaches every repository.
    void Check(string backupContainer, string stanza, CancellationToken cancellationToken);

    void DeleteStanza(string backupContainer, string stanza, CancellationToken cancellationToken);

    void Backup(string backupContainer, string stanza, BackupKind kind, BackupRepository repository, string? migration, CancellationToken cancellationToken);

    // pgBackRest's JSON description of one stanza, or of every stanza when it is null.
    string Info(string backupContainer, string? stanza, CancellationToken cancellationToken);

    // When pgBackRest last dropped waiting changes in the database container since then, or null.
    // Only the container's log says so, since Postgres counts a dropped file as sent.
    DateTimeOffset? LastDroppedChange(string databaseContainer, DateTimeOffset since, CancellationToken cancellationToken);

    // The newest migration the database has applied, or null when it has none.
    string? ReadMigration(string databaseContainer, CancellationToken cancellationToken);
}
