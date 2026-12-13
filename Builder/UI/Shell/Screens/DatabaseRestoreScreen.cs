using System.Diagnostics;
using System.Globalization;
using Builder.Backups;
using Builder.Backups.Files;
using Builder.Backups.Models;
using Builder.Backups.PgBackRest;
using Builder.Backups.PgBackRest.Models;
using Builder.Backups.PgBackRest.Services;
using Builder.Backups.Services;
using Builder.Restores;
using Builder.Restores.Models;
using Builder.Restores.Services;
using Builder.SystemCheck;
using Builder.UI.Shell.Input;
using Builder.UI.Shell.Screens.Components;
using Builder.UI.Shell.Sidebar;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace Builder.UI.Shell.Screens;

// Puts a regular backup, a moment in time or a dump folder in place of a stack's database.
public static class DatabaseRestoreScreen
{
    private const string Title = "Restore the database";
    private const string Latest = "The newest state";
    private const string OneBackup = "One of the backups";
    private const string Moment = "A moment in time";
    private const string Dump = "A backup folder";
    private const string Start = "Restore now";
    private const string Leave = "Go back";
    private const string TimeFormat = "yyyy-MM-dd HH:mm";

    private const string PointStep = "What comes back";
    private const string ConfirmStep = "Confirm";
    private const string RestoreStep = "Restore";
    private const string PointFact = "Restore to";

    public static void Run(Shell shell, ISystemChecker checker, IBackupDocker docker, BackupFolders folders, RegularBackup regular,
        DatabaseRestore restore)
    {
        using var task = shell.BeginTask(Title, [DatabaseTaskPage.DatabaseStep, PointStep, ConfirmStep, RestoreStep, DatabaseTaskPage.DoneStep]);

        try
        {
            string[] notes = ["Alexandria is stopped while the database is replaced. The current database is kept, so the restore can be undone."];

            if (DatabaseTaskPage.Choose(shell, task, Title, notes, checker, docker, RestoreText.WhenStopped) is not { } database) return;

            var heading = Views.Heading(Title, database.Project);
            var (backups, problem) = shell.RunResponsive(() => ListBackups(regular, database, shell.Context.Cancellation.Token));

            ShowBackups(task, backups, problem);

            // What a stopped database or unreadable backups leave out is said where the choice is made.
            var limits = new List<string> { database.Project };

            if (!database.Running) limits.Add(RestoreText.WhenStopped);
            if (problem is not null) limits.Add(problem);

            task.Step(PointStep);

            if (AskPoint(shell, task, Views.Heading(Title, [.. limits]), folders, backups) is not { } point) return;

            task.Step(ConfirmStep);

            if (!Confirm(shell, database, point)) return;

            var context = shell.Context;
            context.CancelledMessage = "Restore cancelled. The previous database is running again.";

            task.Step(RestoreStep);

            var result = DatabaseTaskPage.RunStages<RestoreStage, RestoreResult>(shell, heading, RestoreText.Describe, onStage =>
            {
                // After Ctrl+C this page is gone, so the outcome has to be told on the way out.
                try
                {
                    var finished = restore.Run(database, point, onStage, context.Cancellation.Token);
                    context.CancelledMessage = RestoreText.Summary(finished);

                    return finished;
                }
                catch (RestoreException error)
                {
                    context.CancelledMessage = error.Message;

                    throw;
                }
            });

            task.Step(DatabaseTaskPage.DoneStep);
            ShowResult(shell, heading, result);
        }
        catch (Exception error) when (RestoreException.Explains(error))
        {
            DatabaseTaskPage.Show(shell, Views.Heading(Title), Views.ErrorPanel("The restore did not finish", Markup.Escape(error.Message)));
        }
        finally
        {
            if (!shell.Context.Cancellation.IsCancellationRequested) shell.Context.CancelledMessage = null;
        }
    }

    internal static void ShowResult(Shell shell, IRenderable heading, RestoreResult result) =>
        DatabaseTaskPage.Show(shell,
            heading,
            Views.SuccessPanel("Database restored", Markup.Escape(RestoreText.Summary(result))),
            Views.Blank(),
            Views.InfoPointsPanel("Good to know", [.. result.Warnings, RestoreText.KeptVolume(result)]));

    // Backups is null for a stack without regular backups, which can still restore a dump. Problem
    // says why regular backups that are set up cannot be offered.
    private static (IReadOnlyList<RepositoryBackup>? Backups, string? Problem) ListBackups(RegularBackup regular, AlexandriaDatabase database,
        CancellationToken cancellationToken)
    {
        try
        {
            if (regular.Settings(database, cancellationToken) is null) return (null, null);
        }
        catch (BackupException error)
        {
            Trace.TraceInformation($"Only dumps can be restored into {database.Project}: {error.Message}");

            return (null, null);
        }

        try
        {
            var (_, settings, container) = regular.OpenForRestore(database, cancellationToken);

            return (regular.List(container, settings, cancellationToken), null);
        }
        catch (BackupException error)
        {
            Trace.TraceWarning($"The regular backups of {database.Project} could not be listed: {error.Message}");

            return (null, "Regular backups cannot be offered right now: " + error.Message);
        }
    }

    private static void ShowBackups(ShellTask task, IReadOnlyList<RepositoryBackup>? backups, string? problem)
    {
        if (problem is not null)
        {
            task.Fact(DatabaseTaskPage.RegularFact, "Unreadable", StatTone.Warning);

            return;
        }

        if (backups is null)
        {
            task.Fact(DatabaseTaskPage.RegularFact, "Not set up");

            return;
        }

        task.Fact(DatabaseTaskPage.RegularFact, backups.Count == 1 ? "1 backup" : $"{backups.Count} backups");

        if (backups.Count > 0) task.Fact("Newest", PgBackRestText.When(backups.Max(backup => backup.FinishedAt)));
    }

    private static RestorePoint? AskPoint(Shell shell, ShellTask task, IRenderable heading, BackupFolders folders, IReadOnlyList<RepositoryBackup>? backups)
    {
        var kind = Dump;

        if (backups is { Count: > 0 })
        {
            kind = BackupInputs.Choose(shell, heading, "What should come back?", [Latest, OneBackup, Moment, Dump], Describe);
        }

        var point = kind switch
        {
            Latest => new RestorePoint { Kind = RestorePointKind.Latest },
            OneBackup => AskBackup(shell, task, heading, backups!),
            Moment => AskMoment(shell, backups!),
            Dump => AskDump(shell, folders),
            _ => null,
        };

        if (point?.Kind == RestorePointKind.Latest) task.Fact(PointFact, "Newest state");
        if (point?.Kind == RestorePointKind.Time) task.Fact(PointFact, PgBackRestText.When(point.Time!.Value));
        if (point?.Kind == RestorePointKind.Dump) task.Fact(PointFact, point.DumpFolder!);

        return point;
    }

    private static string Describe(string kind) => kind switch
    {
        Latest => "Everything up to the last minute before now. For a database that broke or got damaged.",
        OneBackup => "The database exactly as one full or incremental backup saw it.",
        Moment => "The database as it was at a time you give, to the second, such as right before a mistake.",
        _ => "A folder made with Back up the database, such as the one an upgrade made.",
    };

    private static RestorePoint? AskBackup(Shell shell, ShellTask task, IRenderable heading, IReadOnlyList<RepositoryBackup> backups)
    {
        var newestFirst = backups.OrderByDescending(backup => backup.FinishedAt).ToArray();
        var choice = Widgets.AskSingleSelect(shell, heading, "Which backup?", newestFirst,
            backup => $"{PgBackRestText.When(backup.FinishedAt)}  {PgBackRestText.Describe(backup)}");
        shell.TakeEscape();

        if (choice is null) return null;

        task.Fact(PointFact, PgBackRestText.When(choice.FinishedAt));

        return new RestorePoint { Kind = RestorePointKind.Backup, Label = choice.Label, Repository = choice.Repository };
    }

    private static RestorePoint? AskMoment(Shell shell, IReadOnlyList<RepositoryBackup> backups)
    {
        var oldest = backups.Min(backup => backup.FinishedAt);
        var text = BackupInputs.Text(shell, Title, [$"In this machine's time, between {PgBackRestText.When(oldest)} and now."], "Restore to",
            TimeFormat, value => ReadMoment(value, oldest) is null ? $"Give a time like {PgBackRestText.When(DateTimeOffset.Now)} in that range." : null);

        return text is null ? null : new RestorePoint { Kind = RestorePointKind.Time, Time = ReadMoment(text, oldest) };
    }

    private static DateTimeOffset? ReadMoment(string text, DateTimeOffset oldest)
    {
        if (!DateTime.TryParseExact(text.Trim(), TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var local)) return null;

        var moment = new DateTimeOffset(local);

        return moment >= oldest && moment <= DateTimeOffset.Now ? moment : null;
    }

    private static RestorePoint? AskDump(Shell shell, BackupFolders folders)
    {
        var folder = BackupInputs.Folder(shell, Views.Heading(Title, "The folder of one backup, with its manifest and SHA256SUMS."), "Backup folder",
            folders.Default, path => File.Exists(Path.Combine(path, BackupFiles.Archive)) ? null : "This folder holds no backup.");

        return folder is null ? null : new RestorePoint { Kind = RestorePointKind.Dump, DumpFolder = folder };
    }

    private static bool Confirm(Shell shell, AlexandriaDatabase database, RestorePoint point)
    {
        var choice = BackupInputs.Choose(shell,
            Views.Heading(Title, database.Project,
                $"{database.Project} is stopped while the database is replaced, so let uploads finish first.",
                "Changes made after the point you chose are gone from the database. The current database is kept in a volume of its own."),
            point.Kind == RestorePointKind.Time ? $"Restore to {PgBackRestText.When(point.Time!.Value)}?" : "Ready?",
            [Start, Leave]);

        return choice == Start;
    }
}
