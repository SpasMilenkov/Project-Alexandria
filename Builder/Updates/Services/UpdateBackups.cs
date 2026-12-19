using System.Diagnostics;
using Builder.Backups;
using Builder.Backups.Files;
using Builder.Backups.Models;
using Builder.Backups.PgBackRest;
using Builder.Backups.PgBackRest.Models;
using Builder.Backups.PgBackRest.Services;
using Builder.Backups.Schedule;
using Builder.Backups.Services;
using Builder.Backups.Status;

namespace Builder.Updates.Services;

// Everything an update has to do about backups: one before it starts, the daily timer, and the
// database's change files while nobody knows yet whether the new version stays.
public sealed class UpdateBackups(IPgBackRestDocker docker, RegularBackup regular, DatabaseBackup dump, BackupFolders folders,
    BackupSchedule schedule, BackupStatusReporter status, IUpdateDocker update)
{
    // Returns what was made, worded for its user. The regular backups when they are set up, since
    // those can also bring back any later moment, and a tested copy otherwise.
    public string BackUp(AlexandriaDatabase database, string version, List<string> warnings, CancellationToken cancellationToken)
    {
        if (Settings(database, cancellationToken) is null)
        {
            var saved = dump.Run(database, "Before " + version, folders.Default, null, cancellationToken);
            warnings.AddRange(saved.Warnings);

            return saved.Folder;
        }

        var made = status.RunReported(database, BackupKind.Full, () => regular.Run(database, BackupKind.Full, null, cancellationToken), warnings,
            cancellationToken);

        return string.Join(", ", made.Backups.Select(PgBackRestText.Describe));
    }

    // Refuses while the timer's backup runs. False when there is no timer to pause.
    public bool PauseSchedule(string project, CancellationToken cancellationToken)
    {
        if (!schedule.Available(cancellationToken) || schedule.Read(project, cancellationToken) is null) return false;

        if (schedule.IsRunning(project, cancellationToken)) throw new UpdateException("The daily backup is running. Wait for it to finish, then update.");

        schedule.Pause(project, cancellationToken);

        return true;
    }

    public void ResumeSchedule(string project) => schedule.Resume(project, CancellationToken.None);

    // The timer starts one particular Builder, and the old one does not know the new version.
    public IReadOnlyList<string> MoveSchedule(string project, string builder)
    {
        if (schedule.Read(project, CancellationToken.None) is not { } current) return [];

        if (current.Starts is null)
        {
            schedule.Resume(project, CancellationToken.None);

            return ["The daily backup's timer was changed by hand, so it still starts what it did before. Set it up again in the Builder to use the new version."];
        }

        return schedule.For(builder).Install(project, current.Time, CancellationToken.None);
    }

    // For the stopped database, after its volume was copied. Returns the stanza to release later, or
    // null when nothing is archived.
    public string? Hold(BackupStack? stack, BackupSettings? settings, CancellationToken cancellationToken)
    {
        if (stack is null || settings is null) return null;

        update.HoldChanges(stack, cancellationToken);

        return settings.Stanza;
    }

    // From here on the backups hold changes of the new version, so the old one cannot come back.
    public void Release(string databaseContainer, string stanza)
    {
        docker.SetArchiving(databaseContainer, stanza, CancellationToken.None);
        update.ReloadDatabase(databaseContainer, CancellationToken.None);
    }

    // Says what is wrong when changes do not reach the backups, or null when they do.
    public string? Check(AlexandriaDatabase database, string stanza)
    {
        try
        {
            if (docker.FindStack(database, CancellationToken.None) is not { } stack || docker.FindBackupContainer(stack, CancellationToken.None) is not { } container)
            {
                return "The backup container is not running, so the database's changes are not backed up.";
            }

            docker.Check(container, stanza, CancellationToken.None);

            return null;
        }
        catch (Exception error) when (BackupException.Explains(error))
        {
            Trace.TraceWarning($"Regular backups of {database.Project} did not pass their check after the update: {error.Message}");

            return error.Message + " Look at the Backups card on the admin page.";
        }
    }

    public (BackupStack? Stack, BackupSettings? Settings) Find(AlexandriaDatabase database, CancellationToken cancellationToken)
    {
        var stack = docker.FindStack(database, cancellationToken);

        return (stack, stack is null ? null : docker.ReadSettings(stack, cancellationToken));
    }

    private BackupSettings? Settings(AlexandriaDatabase database, CancellationToken cancellationToken) => Find(database, cancellationToken).Settings;
}
