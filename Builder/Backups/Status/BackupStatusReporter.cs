using System.Diagnostics;
using System.Globalization;
using Builder.Backups.Models;
using Builder.Backups.PgBackRest.Models;
using Builder.Backups.PgBackRest.Services;
using Builder.Backups.Schedule;

namespace Builder.Backups.Status;

// Writes a stack's backup status for the admin page after every backup and every change to its
// schedule. What it cannot learn this time it keeps from the previous report.
public sealed class BackupStatusReporter(IPgBackRestDocker docker, BackupSchedule schedule, TimeProvider time)
{
    private const string NotReported = "The admin page was not told about this, so it may show older facts until the next backup. ";

    // Null when reported. Never fails the backup or the change it reports on: the warning says what
    // the admin page is missing instead.
    public string? Report(AlexandriaDatabase database, BackupStatusRun? run, CancellationToken cancellationToken) =>
        Write(database, run, null, cancellationToken);

    // When a test restore last succeeded, or null when none did or the status cannot be read.
    public DateTimeOffset? LastTestRestore(AlexandriaDatabase database, CancellationToken cancellationToken)
    {
        if (docker.FindStack(database, cancellationToken) is not { } stack) return null;

        return BackupStatusFile.Read(BackupStatusFile.PathFor(stack.WorkingDirectory, database.Project))?.LastTestRestoreAt;
    }

    // Runs a test restore and reports how it ended. What could not be reported is added to the warnings.
    // A test that could not run is left out, so the last result stands and the next run tries again.
    public T TestReported<T>(AlexandriaDatabase database, Func<T> test, List<string> warnings, CancellationToken cancellationToken)
    {
        var started = time.GetUtcNow();

        try
        {
            var result = test();
            ReportTest(succeeded: true);

            return result;
        }
        catch (BackupException error) when (error.Inconclusive)
        {
            throw;
        }
        catch (Exception error) when (BackupException.Explains(error))
        {
            ReportTest(succeeded: false);

            throw;
        }

        void ReportTest(bool succeeded)
        {
            if (Write(database, null, (started, succeeded), cancellationToken) is { } warning) warnings.Add(warning);
        }
    }

    private string? Write(AlexandriaDatabase database, BackupStatusRun? run, (DateTimeOffset At, bool Succeeded)? test,
        CancellationToken cancellationToken)
    {
        try
        {
            if (docker.FindStack(database, cancellationToken) is not { } stack) return null;
            if (docker.ReadSettings(stack, cancellationToken) is not { } settings) return null;

            var path = BackupStatusFile.PathFor(stack.WorkingDirectory, database.Project);
            var previous = BackupStatusFile.Read(path);
            var now = time.GetUtcNow();
            var (droppedAt, droppedCheckedUntil) = Dropped(database, settings, previous, now, cancellationToken);
            var (testedAt, testFailedAt) = TestRestore(previous, test);

            BackupStatusFile.Write(path, new BackupStatus
            {
                UpdatedAt = now,
                LocalEncrypted = settings.LocalEncrypted,
                S3 = settings.S3,
                Copies = Copies(stack, settings, previous, cancellationToken),
                Schedule = Schedule(database.Project, run, previous, now, cancellationToken),
                LastRun = run ?? previous?.LastRun,
                ChangesDroppedAt = droppedAt,
                DroppedCheckedUntil = droppedCheckedUntil,
                LastTestRestoreAt = testedAt,
                TestRestoreFailedAt = testFailedAt,
            });

            return null;
        }
        catch (Exception error) when (BackupException.Explains(error))
        {
            return NotReported + error.Message;
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            // Such as a pgBackRest report in a shape this version does not know.
            Trace.TraceWarning($"The backup status of {database.Project} was not written: {error}");

            return NotReported + error.Message;
        }
    }

    // Takes a full or incremental backup and reports it however it ends, so a later success replaces
    // an earlier failure on the admin page. What could not be reported is added to the warnings.
    public T RunReported<T>(AlexandriaDatabase database, BackupKind kind, Func<T> backup, List<string> warnings,
        CancellationToken cancellationToken)
    {
        var started = time.GetUtcNow();

        try
        {
            var result = backup();
            ReportRun(BackupOutcome.Succeeded);

            return result;
        }
        catch (Exception error) when (BackupException.Explains(error))
        {
            ReportRun(error is BackupException failed ? failed.Outcome : BackupOutcome.Failed);

            throw;
        }

        void ReportRun(BackupOutcome outcome)
        {
            var run = new BackupStatusRun { At = started, Kind = kind, Outcome = outcome };

            if (Report(database, run, cancellationToken) is { } warning) warnings.Add(warning);
        }
    }

    private IReadOnlyList<BackupStatusCopy> Copies(BackupStack stack, BackupSettings settings, BackupStatus? previous, CancellationToken cancellationToken)
    {
        if (docker.FindBackupContainer(stack, cancellationToken) is not { } container)
        {
            return previous?.Copies ?? [.. RegularBackup.Repositories(settings).Select(repository => new BackupStatusCopy { Repository = repository })];
        }

        var backups = PgBackRestInfo.Backups(docker.Info(container, settings.Stanza, cancellationToken), settings.Stanza);

        return
        [
            .. RegularBackup.Repositories(settings).Select(repository =>
            {
                var newest = backups.Where(backup => backup.Repository == repository).MaxBy(backup => backup.FinishedAt);

                return new BackupStatusCopy { Repository = repository, LastBackupAt = newest?.FinishedAt, Kind = newest?.Kind };
            }),
        ];
    }

    private BackupStatusSchedule? Schedule(string project, BackupStatusRun? run, BackupStatus? previous, DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        // A cron line runs the same command, so an automatic run without a timer means one daily.
        var fromRun = run is { Automatic: true } ? new BackupStatusSchedule { NextRunAt = run.At.AddDays(1) } : null;

        if (!schedule.Available(cancellationToken)) return fromRun ?? previous?.Schedule;

        if (schedule.Read(project, cancellationToken) is not { } current) return fromRun;

        return new BackupStatusSchedule
        {
            Time = current.Time.ToString("HH:mm", CultureInfo.InvariantCulture),
            NextRunAt = NextRun(current.Time, now, time.LocalTimeZone),
        };
    }

    // The timer reads its time on the machine's clock, so the next run is found there too.
    internal static DateTimeOffset NextRun(TimeOnly at, DateTimeOffset now, TimeZoneInfo zone)
    {
        var local = TimeZoneInfo.ConvertTime(now, zone);
        var candidate = local.Date + at.ToTimeSpan();

        if (candidate <= local.DateTime) candidate = candidate.AddDays(1);

        return new DateTimeOffset(candidate, zone.GetUtcOffset(candidate)).ToUniversalTime();
    }

    // A success clears an earlier failure, so the admin page stops warning once a test goes through.
    private static (DateTimeOffset? SucceededAt, DateTimeOffset? FailedAt) TestRestore(BackupStatus? previous, (DateTimeOffset At, bool Succeeded)? test)
    {
        if (test is not { } latest) return (previous?.LastTestRestoreAt, previous?.TestRestoreFailedAt);

        if (latest.Succeeded) return (latest.At, null);

        return (previous?.LastTestRestoreAt, latest.At);
    }

    // Reports written before the check had its own start used the report's time for it.
    private (DateTimeOffset? At, DateTimeOffset CheckedUntil) Dropped(AlexandriaDatabase database, BackupSettings settings,
        BackupStatus? previous, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var since = previous?.DroppedCheckedUntil ?? previous?.UpdatedAt ?? settings.SetUpAt;

        if (!database.Running) return (previous?.ChangesDroppedAt, since);

        try
        {
            return (docker.LastDroppedChange(database.ContainerId, since, cancellationToken) ?? previous?.ChangesDroppedAt, now);
        }
        catch (BackupException error)
        {
            Trace.TraceWarning($"Dropped changes of {database.Project} were not looked for: {error.Message}");

            return (previous?.ChangesDroppedAt, since);
        }
    }
}
