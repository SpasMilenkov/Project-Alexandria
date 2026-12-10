using Builder.Backups.Models;
using Builder.Upgrades.Models;

namespace Builder.Upgrades.Services;

public interface IUpgradeDocker
{
    // Fails when there is nothing to upgrade or the new volume already exists. Changes nothing.
    UpgradeTarget ReadTarget(AlexandriaDatabase database, CancellationToken cancellationToken);

    // Returns the major version of Postgres in the image.
    int BuildImage(UpgradeTarget target, CancellationToken cancellationToken);

    // Running containers of the project that may use the database, in the order they were started.
    IReadOnlyList<string> FindApps(AlexandriaDatabase database, CancellationToken cancellationToken);

    // Who is connected to the database, described for its user.
    IReadOnlyList<string> FindConnections(AlexandriaDatabase database, CancellationToken cancellationToken);

    // The stored password hashes of every role that can log in, as a JSON object from role name to
    // hash, or null when none has a password. Kept as text, since only the new database reads it.
    string? ReadPasswordHashes(AlexandriaDatabase database, CancellationToken cancellationToken);

    void Stop(IReadOnlyList<string> containers, CancellationToken cancellationToken);

    void Start(IReadOnlyList<string> containers, CancellationToken cancellationToken);

    void StartDatabase(AlexandriaDatabase database, CancellationToken cancellationToken);

    // Creates the new volume, loads the backup into it, gives its roles their old passwords and
    // returns what arrived there.
    DatabaseSnapshot Restore(UpgradeTarget target, string archivePath, string? passwordHashes, CancellationToken cancellationToken);

    void RemoveNewVolume(UpgradeTarget target, CancellationToken cancellationToken);

    // Replaces the database container with the one its Compose file describes, and returns its ID.
    string Switch(UpgradeTarget target, CancellationToken cancellationToken);
}
