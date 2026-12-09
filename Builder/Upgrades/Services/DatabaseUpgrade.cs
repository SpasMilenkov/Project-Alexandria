using System.Diagnostics;
using Builder.Backups;
using Builder.Backups.Files;
using Builder.Backups.Models;
using Builder.Backups.Services;
using Builder.Upgrades.Models;

namespace Builder.Upgrades.Services;

// Moves a database to the Postgres version its Compose file asks for, through a tested backup. The
// old container and volume are left alone until the new one holds the same rows, so any failure
// before that point is undone by starting them again.
public sealed class DatabaseUpgrade(IUpgradeDocker docker, DatabaseBackup backup, BackupFolders folders)
{
    internal TimeSpan DisconnectTimeout { get; init; } = TimeSpan.FromSeconds(15);

    public UpgradeResult Run(AlexandriaDatabase database, Action<UpgradeStage>? onStage, CancellationToken cancellationToken)
    {
        if (!database.Running) throw new UpgradeException($"The database of {database.Project} is not running. Start it first.");

        Report(onStage, UpgradeStage.Building);
        var target = docker.ReadTarget(database, cancellationToken);
        var version = docker.BuildImage(target, cancellationToken);

        if (version <= target.CurrentVersion)
        {
            throw new UpgradeException($"The Compose file asks for Postgres {version}, and {database.Project} already runs {target.CurrentVersion}.");
        }

        var apps = docker.FindApps(database, cancellationToken);
        var passwordHashes = docker.ReadPasswordHashes(database, cancellationToken);
        var stopped = new List<string>();
        BackupResult saved;

        try
        {
            saved = Move(database, target, version, apps, passwordHashes, stopped, onStage, cancellationToken);
        }
        catch (Exception error)
        {
            GoBack(database, target, stopped, apps, error);

            if (error is OperationCanceledException || UpgradeException.Explains(error)) throw;

            throw new UpgradeException($"Something unexpected went wrong, so the previous database was started again. {error.Message}");
        }

        // Not cancellable, because stopping halfway through the switch would leave no database running.
        try
        {
            Report(onStage, UpgradeStage.Switching);
            docker.Switch(target, CancellationToken.None);
            Report(onStage, UpgradeStage.Starting);
            docker.Start(apps, CancellationToken.None);
        }
        catch (Exception error)
        {
            throw new UpgradeException($"All data was moved to Postgres {version}, but Alexandria did not start again. {error.Message} " +
                                       $"The old database is still in the volume {target.CurrentVolume}, and the backup is in {saved.Folder}.");
        }

        return new UpgradeResult
        {
            FromVersion = target.CurrentVersion,
            ToVersion = version,
            Tables = saved.Tables,
            Rows = saved.Rows,
            BackupFolder = saved.Folder,
            OldVolume = target.CurrentVolume,
        };
    }

    private BackupResult Move(AlexandriaDatabase database, UpgradeTarget target, int version, IReadOnlyList<string> apps,
        string? passwordHashes, List<string> stopped, Action<UpgradeStage>? onStage, CancellationToken cancellationToken)
    {
        Report(onStage, UpgradeStage.Stopping);
        stopped.AddRange(apps);
        docker.Stop(apps, cancellationToken);
        RequireNoConnections(database, cancellationToken);

        Report(onStage, UpgradeStage.BackingUp);
        var saved = backup.Run(database, $"Before Postgres {version}", folders.Default, null, cancellationToken);

        // Anything that connected meanwhile could have written rows the backup does not have.
        RequireNoConnections(database, cancellationToken);
        stopped.Add(database.ContainerId);
        docker.Stop([database.ContainerId], cancellationToken);

        Report(onStage, UpgradeStage.Restoring);
        var expected = BackupFiles.ReadManifest(saved.Folder).Tables;
        var restored = docker.Restore(target, Path.Combine(saved.Folder, BackupFiles.Archive), passwordHashes, cancellationToken);

        if (RowComparison.FindDifference(expected, restored.Tables) is { } difference)
        {
            throw new UpgradeException("The new database does not match the old one. " + difference);
        }

        cancellationToken.ThrowIfCancellationRequested();

        return saved;
    }

    // A dropped connection takes the terminal with it, and that must not end the upgrade halfway.
    private static void Report(Action<UpgradeStage>? onStage, UpgradeStage stage)
    {
        try
        {
            onStage?.Invoke(stage);
        }
        catch (IOException error)
        {
            Trace.TraceWarning($"The upgrade stage {stage} could not be shown: {error.Message}");
        }
    }

    // Connections of containers that were just stopped take a moment to disappear.
    private void RequireNoConnections(AlexandriaDatabase database, CancellationToken cancellationToken)
    {
        var deadline = DateTime.UtcNow + DisconnectTimeout;

        while (docker.FindConnections(database, cancellationToken) is { Count: > 0 } connections)
        {
            if (DateTime.UtcNow >= deadline)
            {
                throw new UpgradeException($"Something else is still using the database: {string.Join(", ", connections)}. Stop it and try again.");
            }

            cancellationToken.WaitHandle.WaitOne(TimeSpan.FromMilliseconds(500));
            cancellationToken.ThrowIfCancellationRequested();
        }
    }

    // Every step is tried even when one fails, so one problem does not keep the rest stopped.
    private void GoBack(AlexandriaDatabase database, UpgradeTarget target, IReadOnlyList<string> stopped, IReadOnlyList<string> apps, Exception cause)
    {
        var problems = new List<string>();

        foreach (var step in new Action[]
                 {
                     // Docker finishes an interrupted stop by itself, and would do so after the start below.
                     () => docker.Stop(stopped, CancellationToken.None),
                     () => docker.RemoveNewVolume(target, CancellationToken.None),
                     () => docker.StartDatabase(database, CancellationToken.None),
                     () => docker.Start(apps, CancellationToken.None),
                 })
        {
            try
            {
                step();
            }
            catch (Exception error)
            {
                problems.Add(error.Message);
            }
        }

        if (problems.Count == 0) return;

        var reason = cause is OperationCanceledException ? "The upgrade was cancelled." : cause.Message;

        throw new UpgradeException($"{reason} Your data is unchanged in the volume {target.CurrentVolume}, " +
                                   $"but going back did not fully work: {string.Join(" ", problems)}");
    }
}
