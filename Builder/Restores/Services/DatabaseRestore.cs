using System.Diagnostics;
using System.Globalization;
using Builder.Backups;
using Builder.Backups.Files;
using Builder.Backups.Models;
using Builder.Backups.PgBackRest.Models;
using Builder.Backups.PgBackRest.Services;
using Builder.Backups.Services;
using Builder.Backups.Status;
using Builder.Restores.Models;
using Builder.Updates.Services;
using Builder.Upgrades.Services;

namespace Builder.Restores.Services;

// Puts a backup in place of a stack's database. The database is copied to a volume of its own
// first, so any failure before the apps start again copies it back and starts it as it was.
public sealed class DatabaseRestore(IPgBackRestDocker backups, IRestoreDocker docker, IUpgradeDocker stack, TimeProvider time,
    BackupStatusReporter? status = null)
{
    private const long SpareBytes = 512L * 1000 * 1000;

    internal TimeSpan DisconnectTimeout { get; init; } = TimeSpan.FromSeconds(15);

    public RestoreResult Run(AlexandriaDatabase database, RestorePoint point, Action<RestoreStage>? onStage, CancellationToken cancellationToken)
    {
        Report(onStage, RestoreStage.Preparing);
        UpdateFolder.RequireSettled(database.Folder);
        var target = backups.ReadStack(database, cancellationToken);
        var settings = backups.ReadSettings(target, cancellationToken);
        var source = Prepare(target, settings, point, cancellationToken);
        var known = MigrationCheck.FromSource(MigrationCheck.SourceFolder(target.WorkingDirectory)) ?? ReadMigration(database, target, cancellationToken);

        if (point.Kind == RestorePointKind.Dump && MigrationCheck.IsNewer(source.Manifest!.LatestMigration, known))
        {
            throw new RestoreException(NewerMessage(source.Manifest.LatestMigration!, known!));
        }

        var (used, free) = docker.MeasureVolume(target, cancellationToken);

        if (free < used + SpareBytes)
        {
            throw new RestoreException($"Not enough free space on Docker's disk to keep the current database: {BackupText.Size(used + SpareBytes)} needed, " +
                                       $"{BackupText.Size(free)} free.");
        }

        // Apps can still run beside a broken database, and must not write into it while it is replaced.
        var hashes = database.Running ? stack.ReadPasswordHashes(database, cancellationToken) : null;
        var apps = stack.FindApps(database, cancellationToken);
        var kept = $"{target.DataVolume}-before-restore-{time.GetUtcNow().UtcDateTime.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture)}";
        var progress = new RestoreProgress();
        DatabaseSnapshot restored;

        try
        {
            restored = Replace(database, target, settings, point, source, known, hashes, apps, kept, progress, onStage, cancellationToken);
        }
        catch (Exception error)
        {
            GoBack(target, kept, progress, database.Running, apps, error);

            if (error is OperationCanceledException) throw;

            var cause = RestoreException.Explains(error) ? error.Message : "Something unexpected went wrong. " + error.Message;
            var state = progress.Changed ? "The previous database was put back and runs again." : "The database was not changed.";

            throw new RestoreException($"{cause} {state}");
        }

        var warnings = new List<string> { RestoreText.FilesMayDiffer };
        var archiving = progress.PausedArchiving && TryResumeArchiving(target, settings!.Stanza, point.Kind != RestorePointKind.Dump, warnings);

        try
        {
            Report(onStage, RestoreStage.Starting);
            stack.Start(apps, CancellationToken.None);
        }
        catch (Exception error)
        {
            throw new RestoreException($"The backup was restored, but Alexandria did not start again. {error.Message} " +
                                       $"The previous database is in the volume {kept}.") { Restored = true };
        }

        // What the database wrote while it was not sending its changes is missing from the backups,
        // so a full backup becomes the start for everything after the restore.
        if (archiving && source.Container is { } container)
        {
            Report(onStage, RestoreStage.BackingUp);
            warnings.AddRange(BackUpAfterwards(database, target, settings!, container, cancellationToken));
        }
        else if (archiving)
        {
            warnings.Add("The database is restored, but the backup container is not running, so no full backup was taken after it. " +
                         "Take one from the welcome screen once it runs.");
        }

        return new RestoreResult { KeptVolume = kept, Tables = restored.Tables.Count, Rows = restored.Tables.Values.Sum(), Warnings = warnings };
    }

    private RestoreSource Prepare(BackupStack target, BackupSettings? settings, RestorePoint point, CancellationToken cancellationToken)
    {
        if (point.Kind == RestorePointKind.Dump)
        {
            var folder = point.DumpFolder ?? throw new ArgumentException("A dump restore needs its folder.", nameof(point));

            // Checked first, because a damaged dump is only found halfway through loading it.
            BackupFiles.Verify(folder);

            return new RestoreSource
            {
                Manifest = BackupFiles.ReadManifest(folder),
                Archive = Path.Combine(folder, BackupFiles.Archive),
                Container = settings is null ? null : backups.FindBackupContainer(target, cancellationToken),
            };
        }

        if (settings is null) throw new RestoreException($"Regular backups are not set up for {target.Project}, so there is nothing to restore from.");

        var container = backups.FindBackupContainer(target, cancellationToken)
                        ?? throw new RestoreException($"The backup container of {target.Project} is not running. Start the stack with docker compose up.");
        var info = backups.Info(container, settings.Stanza, cancellationToken);

        if (PgBackRestInfo.PostgresMajor(info, settings.Stanza) is { } major && major != target.PostgresMajor)
        {
            throw new RestoreException($"These backups were made with Postgres {major}, and this stack runs {target.PostgresMajor}. " +
                                       "They can only be restored into the same version.");
        }

        if (PgBackRestInfo.Backups(info, settings.Stanza).Count == 0) throw new RestoreException("There is no backup to restore yet.");

        return new RestoreSource { Container = container };
    }

    private DatabaseSnapshot Replace(AlexandriaDatabase database, BackupStack target, BackupSettings? settings, RestorePoint point,
        RestoreSource source, string? known, string? hashes, IReadOnlyList<string> apps, string kept, RestoreProgress progress,
        Action<RestoreStage>? onStage, CancellationToken cancellationToken)
    {
        Report(onStage, RestoreStage.Stopping);
        progress.StoppedApps = true;
        stack.Stop(apps, cancellationToken);

        if (database.Running) RequireNoConnections(database, cancellationToken);

        stack.Stop([target.DatabaseContainer], cancellationToken);

        Report(onStage, RestoreStage.Keeping);
        docker.CopyVolume(target, target.DataVolume, kept, cancellationToken);
        progress.Kept = true;

        Report(onStage, RestoreStage.Restoring);
        progress.Changed = true;

        if (point.Kind == RestorePointKind.Dump)
        {
            docker.StartDatabase(target, cancellationToken);

            // Change files of a load that is rolled back would clash with those the previous
            // database writes next, under the same names, and the backups refuse those for good.
            if (settings is not null && backups.IsArchiving(target.DatabaseContainer, cancellationToken))
            {
                backups.SetArchiving(target.DatabaseContainer, null, cancellationToken);
                backups.RestartDatabase(target.DatabaseContainer, cancellationToken);
                progress.PausedArchiving = true;
            }

            docker.LoadDump(target, source.Archive!, cancellationToken);
        }
        else
        {
            docker.RestoreFromRepository(target, source.Container!, settings!.Stanza, point, cancellationToken);
            progress.PausedArchiving = true;
            docker.StartDatabase(target, cancellationToken);

            // A restore over the same machine keeps the logins the apps use now.
            if (hashes is not null) docker.ApplyPasswordHashes(target, hashes, cancellationToken);
        }

        Report(onStage, RestoreStage.Checking);
        var restored = docker.Report(target, cancellationToken);

        if (source.Manifest is { } manifest && RowComparison.FindDifference(manifest.Tables, restored.Tables) is { } difference)
        {
            throw new RestoreException("The restored database does not match the backup. " + difference);
        }

        if (MigrationCheck.IsNewer(restored.LatestMigration, known))
        {
            throw new RestoreException(NewerMessage(restored.LatestMigration!, known!));
        }

        cancellationToken.ThrowIfCancellationRequested();

        return restored;
    }

    // Not cancellable, and outside the rollback: once the restored database starts with archiving
    // on, it may have sent its changes, and putting the previous database back after that would
    // leave them in the backups to clash with the ones it writes next. A failure is a warning.
    private bool TryResumeArchiving(BackupStack target, string stanza, bool newTimeline, List<string> warnings)
    {
        try
        {
            backups.SetArchiving(target.DatabaseContainer, stanza, CancellationToken.None);

            if (newTimeline) docker.MarkTimelineForArchiving(target, CancellationToken.None);

            backups.RestartDatabase(target.DatabaseContainer, CancellationToken.None);

            return true;
        }
        catch (Exception error)
        {
            Trace.TraceWarning($"Archiving of {target.Project} did not start again after the restore: {error}");
            warnings.Add($"The database is restored, but sending its changes to the backups did not start again, so no full backup was taken after it. {error.Message} " +
                         "Check the Backups card on the admin page, and take a full backup from the welcome screen once changes arrive.");

            return false;
        }
    }

    // A full backup on the restored timeline, so the next incremental ones build on what runs now.
    private List<string> BackUpAfterwards(AlexandriaDatabase database, BackupStack target, BackupSettings settings, string container,
        CancellationToken cancellationToken)
    {
        var warnings = new List<string>();

        try
        {
            // The database runs again by now, even when it was stopped before the restore.
            if (status is null)
            {
                FullBackups(target, settings, container, cancellationToken);
            }
            else
            {
                status.RunReported(database with { Running = true }, BackupKind.Full,
                    () => FullBackups(target, settings, container, cancellationToken), warnings, cancellationToken);
            }
        }
        catch (Exception error) when (BackupException.Explains(error))
        {
            warnings.Add($"The database is restored, but the full backup after it failed: {error.Message} Take one from the welcome screen.");
        }

        return warnings;
    }

    // Returns how many were taken, one for each repository.
    private int FullBackups(BackupStack target, BackupSettings settings, string container, CancellationToken cancellationToken)
    {
        backups.CreateStanza(container, settings.Stanza, cancellationToken);
        backups.Check(container, settings.Stanza, cancellationToken);
        var migration = backups.ReadMigration(target.DatabaseContainer, cancellationToken);
        var repositories = RegularBackup.Repositories(settings);

        foreach (var repository in repositories)
        {
            backups.Backup(container, settings.Stanza, BackupKind.Full, repository, migration, cancellationToken);
        }

        return repositories.Count;
    }

    // Every step is tried even when one fails, so one problem does not keep the rest stopped.
    private void GoBack(BackupStack target, string kept, RestoreProgress progress, bool wasRunning, IReadOnlyList<string> apps, Exception cause)
    {
        var steps = new List<Action>();

        if (progress.Changed)
        {
            steps.Add(() => stack.Stop([target.DatabaseContainer], CancellationToken.None));

            if (progress.Kept) steps.Add(() => docker.CopyVolume(target, kept, target.DataVolume, CancellationToken.None));
        }

        if (wasRunning) steps.Add(() => docker.StartDatabase(target, CancellationToken.None));

        if (progress.StoppedApps) steps.Add(() => stack.Start(apps, CancellationToken.None));

        var problems = new List<string>();

        foreach (var step in steps)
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

        var reason = cause is OperationCanceledException ? "The restore was cancelled." : cause.Message;
        var where = progress.Kept ? $"Your previous database is in the volume {kept}" : "Your previous database is unchanged";

        throw new RestoreException($"{reason} {where}, but putting it back did not fully work: {string.Join(" ", problems)}");
    }

    private string? ReadMigration(AlexandriaDatabase database, BackupStack target, CancellationToken cancellationToken) =>
        database.Running ? backups.ReadMigration(target.DatabaseContainer, cancellationToken) : null;

    // Connections of containers that were just stopped take a moment to disappear.
    private void RequireNoConnections(AlexandriaDatabase database, CancellationToken cancellationToken)
    {
        var deadline = DateTime.UtcNow + DisconnectTimeout;

        while (stack.FindConnections(database, cancellationToken) is { Count: > 0 } connections)
        {
            if (DateTime.UtcNow >= deadline)
            {
                throw new RestoreException($"Something else is still using the database: {string.Join(", ", connections)}. Stop it and try again.");
            }

            cancellationToken.WaitHandle.WaitOne(TimeSpan.FromMilliseconds(500));
            cancellationToken.ThrowIfCancellationRequested();
        }
    }

    private static string NewerMessage(string backup, string known) =>
        $"The backup is from a newer version of Alexandria (database version {backup}) than this one knows ({known}). " +
        "Update Alexandria's source first.";

    // A dropped connection takes the terminal with it, and that must not end the restore halfway.
    private static void Report(Action<RestoreStage>? onStage, RestoreStage stage)
    {
        try
        {
            onStage?.Invoke(stage);
        }
        catch (IOException error)
        {
            Trace.TraceWarning($"The restore stage {stage} could not be shown: {error.Message}");
        }
    }
}
