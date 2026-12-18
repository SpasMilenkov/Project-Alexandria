using System.Diagnostics;
using Builder.Backups;
using Builder.Backups.Files;
using Builder.Backups.Models;
using Builder.Backups.PgBackRest.Models;
using Builder.Backups.PgBackRest.Services;
using Builder.Backups.Services;
using Builder.Backups.Status;
using Builder.Updates.Services;
using Builder.Upgrades.Models;

namespace Builder.Upgrades.Services;

// Moves a database to the Postgres version its Compose file asks for, through a tested backup. The
// old container and volume are left alone until the new one holds the same rows, so any failure
// before that point is undone by starting them again. Regular backups move along to the new version.
public sealed class DatabaseUpgrade(IUpgradeDocker docker, IPgBackRestDocker backups, DatabaseBackup backup, BackupFolders folders,
    BackupStatusReporter? status = null)
{
    private readonly RegularBackup _regular = new(backups);

    internal TimeSpan DisconnectTimeout { get; init; } = TimeSpan.FromSeconds(15);

    // The regular backups an upgrade could not move to the Postgres version that runs now, or null
    // when there is nothing to move. Changes nothing.
    public BackupSettings? PendingBackups(AlexandriaDatabase database, CancellationToken cancellationToken)
    {
        if (!database.Running) return null;

        if (backups.FindStack(database, cancellationToken) is not { } stack || backups.ReadSettings(stack, cancellationToken) is not { } settings)
        {
            return null;
        }

        // A move that failed early can leave the backup container gone, and then only the database's
        // archiving tells.
        var behind = backups.FindBackupContainer(stack, cancellationToken) is { } container &&
                     PgBackRestInfo.PostgresMajor(backups.Info(container, settings.Stanza, cancellationToken), settings.Stanza) is { } major &&
                     major != stack.PostgresMajor;

        return behind || !backups.IsArchiving(database.ContainerId, cancellationToken) ? settings : null;
    }

    // Tries again what an upgrade could not finish. Every step is safe to repeat. The database
    // restarts once to turn archiving on.
    public RegularBackupResult MoveBackups(AlexandriaDatabase database, BackupSettings settings, Action<BackupMoveStage>? onStage,
        CancellationToken cancellationToken)
    {
        Report(onStage, BackupMoveStage.Moving);
        MoveBackupsTo(database, settings, cancellationToken);
        Report(onStage, BackupMoveStage.BackingUp);
        var warnings = new List<string>();

        return FullBackup(database, warnings, cancellationToken) with { Warnings = warnings };
    }

    // Told to the admin page, whose card otherwise keeps showing the backups of the version before.
    private RegularBackupResult FullBackup(AlexandriaDatabase database, List<string> warnings, CancellationToken cancellationToken)
    {
        if (status is null) return _regular.Run(database, BackupKind.Full, null, cancellationToken);

        return status.RunReported(database, BackupKind.Full, () => _regular.Run(database, BackupKind.Full, null, cancellationToken), warnings,
            cancellationToken);
    }

    public UpgradeResult Run(AlexandriaDatabase database, Action<UpgradeStage>? onStage, CancellationToken cancellationToken)
    {
        if (!database.Running) throw new UpgradeException($"The database of {database.Project} is not running. Start it first.");

        UpdateFolder.RequireSettled(database.Folder);
        Report(onStage, UpgradeStage.Building);
        var target = docker.ReadTarget(database, cancellationToken);
        var version = docker.BuildImage(target, cancellationToken);

        if (version <= target.CurrentVersion)
        {
            throw new UpgradeException($"The Compose file asks for Postgres {version}, and {database.Project} already runs {target.CurrentVersion}.");
        }

        var regular = RequireWorkingBackups(database, cancellationToken);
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

        var warnings = new List<string>();
        AlexandriaDatabase upgraded;
        var backupsMoved = false;

        // Not cancellable, because stopping halfway through the switch would leave no database running.
        try
        {
            Report(onStage, UpgradeStage.Switching);
            upgraded = database with { ContainerId = docker.Switch(target, CancellationToken.None) };

            // Before the apps start, so the restart that turns archiving on interrupts nobody.
            Report(onStage, UpgradeStage.MovingBackups);

            if (regular is not null) backupsMoved = TryMoveBackups(upgraded, regular, version, warnings);

            Report(onStage, UpgradeStage.Starting);
            docker.Start(apps, CancellationToken.None);
        }
        catch (Exception error)
        {
            throw new UpgradeException($"All data was moved to Postgres {version}, but Alexandria did not start again. {error.Message} " +
                                       $"The old database is still in the volume {target.CurrentVolume}, and the backup is in {saved.Folder}.");
        }

        Report(onStage, UpgradeStage.FullBackup);

        if (backupsMoved) BackUpNewVersion(upgraded, version, warnings, cancellationToken);

        return new UpgradeResult
        {
            FromVersion = target.CurrentVersion,
            ToVersion = version,
            Tables = saved.Tables,
            Rows = saved.Rows,
            BackupFolder = saved.Folder,
            OldVolume = target.CurrentVolume,
            Warnings = warnings,
        };
    }

    // Backups can only move to the new version after the switch, when nothing can be undone, so they
    // have to work before anything changes. Null for a stack without regular backups.
    private BackupSettings? RequireWorkingBackups(AlexandriaDatabase database, CancellationToken cancellationToken)
    {
        if (backups.FindStack(database, cancellationToken) is not { } stack || backups.ReadSettings(stack, cancellationToken) is not { } settings)
        {
            return null;
        }

        var container = backups.FindBackupContainer(stack, cancellationToken)
                        ?? throw new UpgradeException($"The backup container of {database.Project} is not running. Start the stack with docker compose up, then upgrade.");

        try
        {
            backups.Check(container, settings.Stanza, cancellationToken);
        }
        catch (BackupException error)
        {
            throw new UpgradeException($"Regular backups do not work right now, and they have to for the upgrade to take them along. {error.Message} " +
                                       "Nothing was changed.");
        }

        return settings;
    }

    // A new version starts with archiving off and a new data folder, while the backups still describe
    // the old one.
    private void MoveBackupsTo(AlexandriaDatabase database, BackupSettings settings, CancellationToken cancellationToken)
    {
        var stack = backups.ReadStack(database, cancellationToken);
        backups.SetDataPath(stack, stack.ServerVolume, cancellationToken);
        backups.SetDataPath(stack, stack.ClientVolume, cancellationToken);
        var container = backups.RecreateBackupContainer(stack, cancellationToken);

        backups.UpgradeStanza(container, settings.Stanza, cancellationToken);
        backups.SetArchiving(database.ContainerId, settings.Stanza, cancellationToken);
        backups.RestartDatabase(database.ContainerId, cancellationToken);
        backups.Check(container, settings.Stanza, cancellationToken);
    }

    // Any failure is reported instead of thrown, because the new database runs either way and the
    // apps still have to start.
    private bool TryMoveBackups(AlexandriaDatabase upgraded, BackupSettings settings, int version, List<string> warnings)
    {
        try
        {
            MoveBackupsTo(upgraded, settings, CancellationToken.None);

            return true;
        }
        catch (Exception error)
        {
            Trace.TraceWarning($"Regular backups did not move to Postgres {version}: {error}");
            warnings.Add($"Postgres {version} runs, but regular backups did not move to it, so its changes are not backed up. {error.Message} " +
                         UpgradeText.TryMoveAgain);

            return false;
        }
    }

    // Backups of the old version cannot be restored into the new one, so this is the first that can.
    private void BackUpNewVersion(AlexandriaDatabase upgraded, int version, List<string> warnings, CancellationToken cancellationToken)
    {
        try
        {
            FullBackup(upgraded, warnings, cancellationToken);
        }
        catch (Exception error) when (BackupException.Explains(error) || error is OperationCanceledException)
        {
            var reason = error is OperationCanceledException ? "was cancelled." : "failed: " + error.Message;

            warnings.Add($"Regular backups continue on Postgres {version}, but the first full backup of it {reason} Take one from the welcome screen.");
        }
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
    private static void Report<TStage>(Action<TStage>? onStage, TStage stage)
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
