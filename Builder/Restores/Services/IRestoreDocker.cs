using Builder.Backups.Models;
using Builder.Backups.PgBackRest.Models;
using Builder.Restores.Models;

namespace Builder.Restores.Services;

public interface IRestoreDocker
{
    // What the data volume holds and what Docker's disk has free, in bytes.
    (long Used, long Free) MeasureVolume(BackupStack stack, CancellationToken cancellationToken);

    // Replaces everything in the target volume with a copy of the source, creating it when missing.
    void CopyVolume(BackupStack stack, string source, string target, CancellationToken cancellationToken);

    // Writes a pgBackRest backup into the stopped database's volume. WAL is replayed when it starts.
    void RestoreFromRepository(BackupStack stack, string backupContainer, string stanza, RestorePoint point, CancellationToken cancellationToken);

    // Starts the database and waits until it has finished recovering and accepts writes.
    void StartDatabase(BackupStack stack, CancellationToken cancellationToken);

    // Replaces the running database's contents with a dump.
    void LoadDump(BackupStack stack, string archivePath, CancellationToken cancellationToken);

    DatabaseSnapshot Report(BackupStack stack, CancellationToken cancellationToken);

    void ApplyPasswordHashes(BackupStack stack, string hashes, CancellationToken cancellationToken);

    // Queues the running database's timeline history file for archiving at its next start.
    void MarkTimelineForArchiving(BackupStack stack, CancellationToken cancellationToken);
}
