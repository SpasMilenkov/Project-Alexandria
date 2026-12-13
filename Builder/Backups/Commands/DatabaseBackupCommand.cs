using System.Diagnostics;
using Builder.Backups.Files;
using Builder.Backups.Models;
using Builder.Backups.PgBackRest;
using Builder.Backups.PgBackRest.Models;
using Builder.Backups.PgBackRest.Services;
using Builder.Backups.Services;
using Builder.Backups.Status;
using Builder.Restores.Services;
using Builder.SystemCheck;

namespace Builder.Backups.Commands;

// `--backup database`: one backup without the wizard or any questions, so a schedule can run it.
public sealed class DatabaseBackupCommand(ISystemChecker checker, IBackupDocker docker, BackupFolders folders, TimeProvider time,
    RegularBackup regular, BackupStatusReporter reporter, TestRestore test)
{
    public int Run(BackupRequest request, TextWriter output, TextWriter errors, CancellationToken cancellationToken)
    {
        AlexandriaDatabase database;

        try
        {
            if (checker.GetDockerContextError() is { } contextError) throw new BackupException(contextError);

            database = Choose(docker.FindDatabases(cancellationToken), request.Project);

            if (request.Automatic || request.Kind is not null) RunRegular(database, request, output, cancellationToken);
        }
        catch (Exception error) when (BackupException.Explains(error))
        {
            errors.WriteLine((request.TestRestore ? "Nothing was tested. " : "No backup was made. ") + error.Message);

            return 1;
        }

        if (request.TestRestore) return RunTest(database, output, errors, cancellationToken);

        if (request.Kind is not null) return 0;

        if (request.Automatic)
        {
            // A failed test is reported on its own, and a nonzero exit would make the timer back up again.
            if (TestDue(database, cancellationToken)) RunTest(database, output, output, cancellationToken);

            return 0;
        }

        return RunCopy(database, request, output, errors, cancellationToken);
    }

    private int RunCopy(AlexandriaDatabase database, BackupRequest request, TextWriter output, TextWriter errors, CancellationToken cancellationToken)
    {
        try
        {
            output.WriteLine($"Backing up the database of {database.Project}. Alexandria can stay in use.");

            var result = new DatabaseBackup(docker, folders, time).Run(database, request.Name, request.Folder ?? folders.Default,
                stage => output.WriteLine($"  {BackupText.Describe(stage)}..."), cancellationToken);

            output.WriteLine();
            output.WriteLine("Backup saved and tested: " + result.Folder);
            output.WriteLine(BackupText.Contents(result));
            output.WriteLine(BackupText.FilesNotIncluded);

            foreach (var warning in result.Warnings)
            {
                output.WriteLine("Warning: " + warning);
            }

            return 0;
        }
        catch (Exception error) when (BackupException.Explains(error))
        {
            errors.WriteLine("No backup was made. " + error.Message);

            return 1;
        }
    }

    // Reported either way, because a failed scheduled backup is what the admin page must show.
    private void RunRegular(AlexandriaDatabase database, BackupRequest request, TextWriter writer, CancellationToken cancellationToken)
    {
        var started = time.GetUtcNow();
        var kind = request.Kind ?? BackupKind.Incremental;

        try
        {
            if (request.Automatic) kind = regular.Due(database, started, cancellationToken);

            writer.WriteLine($"{PgBackRestText.Describe(kind)} of {database.Project}. Alexandria can stay in use.");

            var result = regular.Run(database, kind, repository => writer.WriteLine($"  Back up into the {PgBackRestText.Repository(repository)}..."),
                cancellationToken);

            writer.WriteLine();

            foreach (var backup in result.Backups)
            {
                writer.WriteLine($"Saved {PgBackRestText.Describe(backup)} ({backup.Label}).");
            }

            writer.WriteLine(BackupText.FilesNotIncluded);
            Report(BackupOutcome.Succeeded);
        }
        catch (Exception error) when (BackupException.Explains(error))
        {
            Report(error is BackupException backup ? backup.Outcome : BackupOutcome.Failed);

            throw;
        }

        void Report(BackupOutcome outcome)
        {
            var run = new BackupStatusRun { At = started, Kind = kind, Outcome = outcome, Automatic = request.Automatic };

            if (reporter.Report(database, run, cancellationToken) is { } warning) writer.WriteLine("Warning: " + warning);
        }
    }

    // When the status cannot say, the test runs, since a needless test costs less than a missed one.
    private bool TestDue(AlexandriaDatabase database, CancellationToken cancellationToken)
    {
        try
        {
            return TestRestore.IsDue(reporter.LastTestRestore(database, cancellationToken), time.GetUtcNow());
        }
        catch (BackupException error)
        {
            Trace.TraceWarning($"The last test restore of {database.Project} could not be looked up: {error.Message}");

            return true;
        }
    }

    private int RunTest(AlexandriaDatabase database, TextWriter output, TextWriter errors, CancellationToken cancellationToken)
    {
        var warnings = new List<string>();

        output.WriteLine();
        output.WriteLine($"Test restore of {database.Project}. Alexandria can stay in use, and the backups are only read.");

        try
        {
            var restored = reporter.TestReported(database, () => test.Run(database,
                repository => output.WriteLine($"  Restore the {PgBackRestText.Repository(repository)}'s newest backup and check it..."), cancellationToken),
                warnings, cancellationToken);

            output.WriteLine();

            foreach (var backup in restored)
            {
                output.WriteLine($"Restored {PgBackRestText.Describe(backup)} ({backup.Label}) with every change after it, and found nothing damaged.");
            }

            return 0;
        }
        catch (Exception error) when (BackupException.Explains(error))
        {
            errors.WriteLine(error.Message);

            return 1;
        }
        finally
        {
            foreach (var warning in warnings)
            {
                output.WriteLine("Warning: " + warning);
            }
        }
    }

    internal static AlexandriaDatabase Choose(IReadOnlyList<AlexandriaDatabase> databases, string? project)
    {
        if (databases.Count == 0) throw new BackupException("No Alexandria database was found in Docker.");

        var known = string.Join(", ", databases.Select(BackupText.Describe));
        var matching = databases.Where(database => project is null || database.Project == project).ToArray();

        return matching.Length switch
        {
            0 => throw new BackupException($"There is no Alexandria project named {project}. Found: {known}."),
            1 => matching[0],
            _ => throw new BackupException($"There is more than one Alexandria database. Choose one with --project. Found: {known}."),
        };
    }
}
