using Builder.Backups.Models;

namespace Builder.Backups.Services;

public interface IBackupDocker
{
    IReadOnlyList<AlexandriaDatabase> FindDatabases(CancellationToken cancellationToken);

    DatabaseFacts ReadFacts(AlexandriaDatabase database, CancellationToken cancellationToken);

    // Writes the dump and returns the row counts of the same moment, while the database stays in use.
    DatabaseSnapshot Dump(AlexandriaDatabase database, Stream output, CancellationToken cancellationToken);

    // Restores the dump into a temporary container and returns what arrived there.
    DatabaseSnapshot TestRestore(AlexandriaDatabase database, string dumpPath, CancellationToken cancellationToken);

    // Containers of earlier test restores that were killed before they could clean up.
    void RemoveLeftovers(CancellationToken cancellationToken);
}
