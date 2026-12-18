using Builder.Backups.Models;
using Builder.Updates.Services;

namespace Builder.Updates.Models;

// What the check found out about the installation and the release, before anything is changed.
public sealed record UpdatePlan
{
    public required ReleaseFolder Release { get; init; }
    public required InstalledVersion Installed { get; init; }
    public required AlexandriaDatabase Database { get; init; }
    public required IReadOnlyList<StackContainer> Containers { get; init; }

    // Those going back needs: the database's and the message hub's.
    public required IReadOnlyList<string> Volumes { get; init; }

    // How many changes to the database's structure the release brings.
    public required int Migrations { get; init; }

    public required long NeededBytes { get; init; }
    public required long FreeBytes { get; init; }

    // The sections of the changelog the installation does not have yet.
    public required IReadOnlyList<string> Notes { get; init; }
}
