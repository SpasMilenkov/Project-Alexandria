using Builder.Backups.Models;
using Builder.Backups.PgBackRest.Models;
using Builder.Backups.Status;

namespace Builder.Backups.PgBackRest.Services;

// A full or incremental backup into every repository the stack was set up with.
public sealed class RegularBackup(IPgBackRestDocker docker)
{
    // Weekly fulls keep every restore point within the 21 days of retention. The half day of slack
    // lets a daily run at the same hour count a full from a week ago, even when it starts a little
    // earlier than that one did.
    private static readonly TimeSpan FullAfter = TimeSpan.FromDays(7) - TimeSpan.FromHours(12);

    public static IReadOnlyList<BackupRepository> Repositories(BackupSettings settings) => settings.S3
        ? [BackupRepository.Folder, BackupRepository.Bucket]
        : [BackupRepository.Folder];

    // Null when regular backups are not set up. Fails for a stack whose Compose file has no backup container.
    public BackupSettings? Settings(AlexandriaDatabase database, CancellationToken cancellationToken) =>
        docker.ReadSettings(docker.ReadStack(database, cancellationToken), cancellationToken);

    // The settings, the running backup container and what it holds. Fails when backups are not set up.
    public (BackupStack Stack, BackupSettings Settings, string Container) Open(AlexandriaDatabase database, CancellationToken cancellationToken)
    {
        if (!database.Running)
        {
            throw new BackupException($"The database of {database.Project} is not running. Start it first.") { Outcome = BackupOutcome.StackStopped };
        }

        return OpenForRestore(database, cancellationToken);
    }

    // The same without the database, since restoring is how a broken one comes back. The backup
    // container keeps running when only the database stopped.
    public (BackupStack Stack, BackupSettings Settings, string Container) OpenForRestore(AlexandriaDatabase database, CancellationToken cancellationToken)
    {
        var stack = docker.ReadStack(database, cancellationToken);
        var settings = docker.ReadSettings(stack, cancellationToken)
                       ?? throw new BackupException($"Regular backups are not set up for {database.Project}. Set them up in the Builder first.");
        var container = docker.FindBackupContainer(stack, cancellationToken)
                        ?? throw new BackupException($"The backup container of {database.Project} is not running. Start the stack with docker compose up.")
                        {
                            Outcome = BackupOutcome.StackStopped,
                        };

        return (stack, settings, container);
    }

    public IReadOnlyList<RepositoryBackup> List(string container, BackupSettings settings, CancellationToken cancellationToken) =>
        PgBackRestInfo.Backups(docker.Info(container, settings.Stanza, cancellationToken), settings.Stanza);

    // What a scheduled run takes: full when a repository has no full backup from the last week.
    public BackupKind Due(AlexandriaDatabase database, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var (_, settings, container) = Open(database, cancellationToken);

        return Due(List(container, settings, cancellationToken), Repositories(settings), now);
    }

    internal static BackupKind Due(IReadOnlyList<RepositoryBackup> backups, IReadOnlyList<BackupRepository> repositories, DateTimeOffset now)
    {
        foreach (var repository in repositories)
        {
            var fulls = backups.Where(backup => backup.Repository == repository && backup.Kind == BackupKind.Full).ToArray();

            if (fulls.Length == 0 || now - fulls.Max(backup => backup.StartedAt) >= FullAfter) return BackupKind.Full;
        }

        return BackupKind.Incremental;
    }

    // Each repository is tried even when another fails, since one copy is better than none.
    public RegularBackupResult Run(AlexandriaDatabase database, BackupKind kind, Action<BackupRepository>? onRepository, CancellationToken cancellationToken)
    {
        var (_, settings, container) = Open(database, cancellationToken);
        var migration = docker.ReadMigration(database.ContainerId, cancellationToken);
        var before = List(container, settings, cancellationToken).Select(backup => (backup.Label, backup.Repository)).ToHashSet();
        var problems = new List<string>();
        var failed = new List<BackupRepository>();
        var repositories = Repositories(settings);

        foreach (var repository in repositories)
        {
            onRepository?.Invoke(repository);

            try
            {
                docker.Backup(container, settings.Stanza, kind, repository, migration, cancellationToken);
            }
            catch (BackupException error)
            {
                problems.Add($"{PgBackRestText.Repository(repository)}: {error.Message}");
                failed.Add(repository);
            }
        }

        var made = List(container, settings, cancellationToken).Where(backup => !before.Contains((backup.Label, backup.Repository))).ToArray();

        if (problems.Count > 0)
        {
            var saved = made.Length == 0 ? "No backup was saved." : "Saved: " + string.Join(", ", made.Select(PgBackRestText.Describe)) + ".";

            throw new BackupException($"{saved} Failed: {string.Join(" ", problems)}") { Outcome = Outcome(failed, repositories.Count) };
        }

        return new RegularBackupResult { Backups = made };
    }

    // Naming the one copy that failed tells the admin the other one is still fresh.
    private static BackupOutcome Outcome(IReadOnlyList<BackupRepository> failed, int repositories)
    {
        if (failed.Count != 1 || repositories == 1) return BackupOutcome.Failed;

        return failed[0] == BackupRepository.Folder ? BackupOutcome.FolderFailed : BackupOutcome.BucketFailed;
    }
}
