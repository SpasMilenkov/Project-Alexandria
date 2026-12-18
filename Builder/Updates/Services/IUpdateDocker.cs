using Builder.Backups.PgBackRest.Models;
using Builder.Updates.Models;

namespace Builder.Updates.Services;

public interface IUpdateDocker
{
    // Every container of the project, running or not, without the ones started by hand.
    IReadOnlyList<StackContainer> ReadContainers(string project, CancellationToken cancellationToken);

    // What the volumes hold together and what Docker's disk has free, in bytes.
    (long Used, long Free) Measure(string helperImage, IReadOnlyList<string> volumes, CancellationToken cancellationToken);

    long MeasureImages(IReadOnlyList<string> imageIds, CancellationToken cancellationToken);

    void Stop(IReadOnlyList<string> containers, CancellationToken cancellationToken);

    void RemoveContainers(IReadOnlyList<string> containers, CancellationToken cancellationToken);

    // Gives the image another name, taking the name over from whichever image had it.
    void TagImage(string image, string name, CancellationToken cancellationToken);

    void RemoveImageName(string name, CancellationToken cancellationToken);

    // Replaces everything in the target volume with a copy of the source, creating the target when
    // missing. Refuses without touching the target when the source is missing.
    void CopyVolume(string helperImage, string source, string target, CancellationToken cancellationToken);

    void RemoveVolume(string volume, CancellationToken cancellationToken);

    // Makes the stopped database keep its change files to itself when it starts.
    void HoldChanges(BackupStack stack, CancellationToken cancellationToken);

    // Applies settings the running database can change without a restart.
    void ReloadDatabase(string container, CancellationToken cancellationToken);

    ServerState ReadServer(string project, CancellationToken cancellationToken);

    // Whether the server is changing the database's structure right now. False when the database does not say.
    bool IsMigrating(string project, CancellationToken cancellationToken);
}
