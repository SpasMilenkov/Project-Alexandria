using System.Text.RegularExpressions;
using Builder.Backups;
using Builder.Backups.Models;
using Builder.Backups.PgBackRest.Services;
using Builder.Docker;
using Builder.Restores.Services;
using Builder.Updates.Models;
using Builder.Workflow;

namespace Builder.Updates.Services;

// Finds out whether an installation can take this release, without changing anything.
public sealed partial class UpdateCheck(IDockerService docker, IUpdateDocker update, IPgBackRestDocker database)
{
    // For the source, a change of the database's structure and everything that grows meanwhile.
    private const long SpareBytes = 2L * 1000 * 1000 * 1000;

    public UpdatePlan Run(string folder, ReleaseFolder release, AlexandriaDatabase found, CancellationToken cancellationToken)
    {
        var saved = InstallationLoader.ReadSaved(folder);

        if (saved.SchemaVersion != 2)
        {
            throw new UpdateException("This installation was set up by a Builder from before there were updates. " +
                                      "Run the normal setup on its settings folder first.");
        }

        var installed = InstalledVersion.Of(saved);
        RequireNewer(installed, release);
        RequireSamePostgres(folder, release);

        docker.Configure(saved, cancellationToken);
        docker.VerifyInstallationOwnership(folder, saved);
        RequireReady(folder, installed);

        var applied = database.ReadMigration(found.ContainerId, cancellationToken);

        if (MigrationCheck.IsNewer(applied, MigrationCheck.FromSource(release.Source)))
        {
            throw new UpdateException($"The database was already changed by a newer Alexandria ({applied}) than {release.Label}. Use a newer Builder.");
        }

        var containers = update.ReadContainers(saved.ProjectName, cancellationToken);
        var volumes = KeptVolumes(containers);
        var helper = containers.First(container => container.Service == StackServices.Database).ImageId;
        var (used, free) = update.Measure(helper, volumes, cancellationToken);
        var previous = new UpdateFolder(folder).Read();

        // What is kept of the update before this one makes room first.
        if (previous is { Phase: UpdatePhase.Finished, Volumes.Count: > 0 })
        {
            free += update.Measure(helper, previous.Volumes.Select(volume => volume.KeptAs).ToArray(), cancellationToken).Used;
        }

        var images = update.MeasureImages(BuiltImages(saved.ProjectName, containers).Select(container => container.ImageId).Distinct().ToArray(),
            cancellationToken);

        return new UpdatePlan
        {
            Release = release,
            Installed = installed,
            Database = found,
            Containers = containers,
            Volumes = volumes,
            Migrations = MigrationCheck.CountNewer(release.Source, applied),
            NeededBytes = used + images + SpareBytes,
            FreeBytes = free,
            Notes = ReleaseNotes.Since(release.Source, installed),
        };
    }

    // Images without a name of their own, which Compose names after the project when it builds them.
    internal static IEnumerable<StackContainer> BuiltImages(string project, IReadOnlyList<StackContainer> containers) =>
        containers.Where(container => container.ImageName.StartsWith(project + "-", StringComparison.Ordinal));

    private static void RequireNewer(InstalledVersion installed, ReleaseFolder release)
    {
        if (installed.Label == release.Label) throw new UpdateException($"Alexandria {release.Label} is already installed. There is nothing to update.");

        if (installed.Number > release.Number)
        {
            throw new UpdateException($"This installation runs {installed.Display}, which is newer than this Builder ({release.Label}). " +
                                      "Going back to an older version is not possible.");
        }
    }

    // The new Postgres cannot open the data folder of another major version.
    private static void RequireSamePostgres(string folder, ReleaseFolder release)
    {
        var installed = PostgresVolume().Match(File.ReadAllText(Path.Combine(folder, "docker-compose.yml"))).Value;
        var template = Path.Combine(release.Folder, "Templates", "Local", "docker-compose", "storage.yml.template");
        var wanted = PostgresVolume().Match(File.ReadAllText(template)).Value;

        if (installed != wanted)
        {
            throw new UpdateException($"Alexandria {release.Label} needs another major version of Postgres, which this update cannot change. " +
                                      "Nothing was changed.");
        }
    }

    // Something that is broken already would look like a failure of the new version, and could not be
    // checked after going back either.
    private void RequireReady(string folder, InstalledVersion installed)
    {
        var readiness = ContainerReadiness.Evaluate(docker.GetExpectedServices(folder), docker.GetServiceStatuses(folder), StackServices.OneShot);

        if (!readiness.Ready)
        {
            throw new UpdateException("Alexandria is not fully running, so it cannot be updated now. " + string.Join("; ", readiness.Problems) +
                                      $". If its last setup did not finish, finish that first with the Builder of {installed.Display}.");
        }
    }

    private static string[] KeptVolumes(IReadOnlyList<StackContainer> containers) => StackServices.KeptPaths
        .Select(kept => containers.FirstOrDefault(container => container.Service == kept.Key)?.Volumes.GetValueOrDefault(kept.Value)
                        ?? throw new BackupException($"The volume of {kept.Key} was not found, so it could not be kept for going back."))
        .ToArray();

    [GeneratedRegex(@"postgres_\d+_local_data")]
    private static partial Regex PostgresVolume();
}
