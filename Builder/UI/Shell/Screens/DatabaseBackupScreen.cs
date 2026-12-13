using System.Diagnostics;
using Builder.Backups;
using Builder.Backups.Files;
using Builder.Backups.Models;
using Builder.Backups.PgBackRest;
using Builder.Backups.PgBackRest.Models;
using Builder.Backups.PgBackRest.Services;
using Builder.Backups.Services;
using Builder.Backups.Status;
using Builder.Restores.Services;
using Builder.SystemCheck;
using Builder.UI.Shell.Input;
using Builder.UI.Shell.Screens.Components;
using Builder.UI.Theming;
using Builder.Workflow;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace Builder.UI.Shell.Screens;

// The backup opened from the entry screen. It works on any Alexandria stack Docker knows, so it
// needs no settings folder and changes no installation.
public static class DatabaseBackupScreen
{
    private const string Title = "Back up the database";

    private const string Copy = "A tested copy in a folder of its own";
    private const string Full = "A full regular backup";
    private const string Incremental = "An incremental regular backup";
    private const string Test = "A test restore of the regular backups";

    private const string KindStep = "Kind";
    private const string NameStep = "Name";
    private const string FolderStep = "Folder";
    private const string BackUpStep = "Back up";
    private const string TestStep = "Test restore";

    private static readonly string[] CopySteps = [DatabaseTaskPage.DatabaseStep, KindStep, NameStep, FolderStep, BackUpStep, DatabaseTaskPage.DoneStep];

    public static void Run(Shell shell, ISystemChecker checker, IBackupDocker docker, BackupFolders folders, TimeProvider time,
        RegularBackup? regular = null, BackupStatusReporter? reporter = null, TestRestore? test = null)
    {
        using var task = shell.BeginTask(Title, CopySteps);

        try
        {
            string[] notes = ["Alexandria can stay in use while the backup is made.", BackupText.FilesNotIncluded];

            if (DatabaseTaskPage.Choose(shell, task, Title, notes, checker, docker) is not { } database) return;

            var kind = Copy;
            var hasRegular = regular is not null && shell.RunResponsive(() => HasRegularBackups(regular, database, shell.Context.Cancellation.Token));

            task.Fact(DatabaseTaskPage.RegularFact, hasRegular ? "Set up" : "Not set up");

            if (hasRegular)
            {
                task.Step(KindStep);

                string[] kinds = test is null ? [Copy, Full, Incremental] : [Copy, Full, Incremental, Test];
                kind = BackupInputs.Choose(shell, Views.Heading(Title, database.Project), "Which backup?", kinds, Describe);
            }
            else
            {
                task.Steps(CopySteps.Where(step => step != KindStep).ToArray());
            }

            if (kind is not null) task.Fact(KindStep, ShortKind(kind));

            if (kind is Test)
            {
                task.Steps([DatabaseTaskPage.DatabaseStep, KindStep, TestStep, DatabaseTaskPage.DoneStep]);
                RunTest(shell, task, test!, reporter, database);

                return;
            }

            if (kind is Full or Incremental)
            {
                task.Steps([DatabaseTaskPage.DatabaseStep, KindStep, BackUpStep, DatabaseTaskPage.DoneStep]);
                RunRegular(shell, task, regular!, reporter, database, kind == Full ? BackupKind.Full : BackupKind.Incremental);

                return;
            }

            if (kind is null) return;

            task.Step(NameStep);

            if (AskName(shell) is not { } name) return;

            task.Step(FolderStep);

            if (AskFolder(shell, folders) is not { } folder) return;

            task.Fact(DatabaseTaskPage.FolderFact, folder);
            task.Step(BackUpStep);

            var result = BackUp(shell, new DatabaseBackup(docker, folders, time), database, name, folder);

            task.Step(DatabaseTaskPage.DoneStep);
            ShowResult(shell, database, result);
        }
        catch (Exception error) when (BackupException.Explains(error))
        {
            DatabaseTaskPage.Show(shell, Views.Heading(Title), Views.ErrorPanel("No backup was made", Markup.Escape(error.Message)));
        }
    }

    private static string Describe(string kind) => kind switch
    {
        Copy => "A dump with its own checksums, for keeping or moving elsewhere, such as before an upgrade.",
        Full => "A complete copy into the regular backups. Later incremental ones build on it.",
        Test => "Restores each copy's newest backup with every change after it into a throwaway database and checks it. Changes nothing.",
        _ => "Only what changed since the last regular backup, so it is small and quick.",
    };

    private static string ShortKind(string kind) => kind switch
    {
        Copy => "Tested copy",
        Full => "Full",
        Test => "Test restore",
        _ => "Incremental",
    };

    private static bool HasRegularBackups(RegularBackup regular, AlexandriaDatabase database, CancellationToken cancellationToken)
    {
        try
        {
            return regular.Settings(database, cancellationToken) is not null;
        }
        catch (BackupException error)
        {
            Trace.TraceInformation($"Only copies can be made of {database.Project}: {error.Message}");

            return false;
        }
    }

    private static void RunRegular(Shell shell, ShellTask task, RegularBackup regular, BackupStatusReporter? reporter, AlexandriaDatabase database,
        BackupKind kind)
    {
        var heading = Views.Heading(Title, database.Project);
        var token = shell.Context.Cancellation.Token;
        var warnings = new List<string>();

        task.Step(BackUpStep);
        shell.SetMain(() => new Rows(
            heading,
            new Markup($"[bold {Theme.Active.Ac}]{Views.SpinnerFrame()}[/] {Markup.Escape(PgBackRestText.Describe(kind))}…")), [], animated: true);

        var result = shell.RunResponsive(() => reporter is null
            ? regular.Run(database, kind, null, token)
            : reporter.RunReported(database, kind, () => regular.Run(database, kind, null, token), warnings, token));

        task.Step(DatabaseTaskPage.DoneStep);

        var parts = new List<IRenderable>
        {
            heading,
            Views.SuccessPanel("Backup saved", Markup.Escape(string.Join("\n", result.Backups.Select(PgBackRestText.Describe)))),
            Views.Blank(),
            Views.InfoPointsPanel("Good to know", [BackupText.FilesNotIncluded]),
        };

        if (warnings.Count > 0) parts.Add(Views.AttentionPanel("Keep in mind", warnings, severe: false));

        DatabaseTaskPage.Show(shell, [.. parts]);
    }

    private static void RunTest(Shell shell, ShellTask task, TestRestore test, BackupStatusReporter? reporter, AlexandriaDatabase database)
    {
        var heading = Views.Heading(Title, database.Project);
        var token = shell.Context.Cancellation.Token;
        var warnings = new List<string>();

        task.Step(TestStep);
        shell.SetMain(() => new Rows(
            heading,
            new Markup($"[bold {Theme.Active.Ac}]{Views.SpinnerFrame()}[/] Restoring the newest backups into a throwaway database and checking them…")),
            [], animated: true);

        IReadOnlyList<RepositoryBackup> restored;

        try
        {
            restored = shell.RunResponsive(() => reporter is null
                ? test.Run(database, null, token)
                : reporter.TestReported(database, () => test.Run(database, null, token), warnings, token));
        }
        catch (Exception error) when (BackupException.Explains(error))
        {
            var title = error is BackupException { Inconclusive: true } ? "The test restore could not run" : "The test restore failed";
            IRenderable[] failed = [heading, Views.ErrorPanel(title, Markup.Escape(error.Message))];
            DatabaseTaskPage.Show(shell, warnings.Count > 0 ? [.. failed, Views.AttentionPanel("Keep in mind", warnings, severe: false)] : failed);

            return;
        }

        task.Step(DatabaseTaskPage.DoneStep);

        var lines = restored.Select(backup => $"{PgBackRestText.Describe(backup)}, with every change after it");

        var parts = new List<IRenderable>
        {
            heading,
            Views.SuccessPanel("The backups restore", Markup.Escape(string.Join("\n", lines))),
            Views.Blank(),
            Views.InfoPointsPanel("Good to know", ["The copies were checked for damaged tables and indexes, then removed. The backups were only read."]),
        };

        if (warnings.Count > 0) parts.Add(Views.AttentionPanel("Keep in mind", warnings, severe: false));

        DatabaseTaskPage.Show(shell, [.. parts]);
    }

    private static string? AskName(Shell shell)
    {
        var name = Widgets.AskText(
            shell,
            Views.Heading(Title, "A name helps you find this backup later, for example \"Before the upgrade\"."),
            new TextFieldSpec
            {
                Label = "Name (optional)",
                Hint = "It becomes part of the folder name, so leave out anything private.",
                Validator = BackupName.Validate,
            });

        return shell.TakeEscape() ? null : name;
    }

    private static string? AskFolder(Shell shell, BackupFolders folders)
    {
        var launchDirectory = shell.Context.LaunchDirectory;
        var input = Widgets.AskText(
            shell,
            Views.Heading(Title, "Each backup gets its own folder in here. A different disk than the database's is safest."),
            new TextFieldSpec
            {
                Label = "Save backups in",
                Initial = folders.Default,
                Validator = value => PathResolver.TryResolve(value, launchDirectory, out var path, out var error)
                    ? folders.Validate(path)
                    : error,
            });

        if (shell.TakeEscape()) return null;

        PathResolver.TryResolve(input, launchDirectory, out var folder, out _);

        return folder;
    }

    private static BackupResult BackUp(Shell shell, DatabaseBackup backup, AlexandriaDatabase database, string name, string folder) =>
        DatabaseTaskPage.RunStages<BackupStage, BackupResult>(shell, Views.Heading(Title, database.Project), BackupText.Describe,
            onStage => backup.Run(database, name, folder, onStage, shell.Context.Cancellation.Token));

    private static void ShowResult(Shell shell, AlexandriaDatabase database, BackupResult result)
    {
        var parts = new List<IRenderable>
        {
            Views.Heading(Title, database.Project),
            Views.SuccessPanel("Backup saved and tested", Markup.Escape(BackupText.Contents(result))),
            Views.Facts([("Folder", result.Folder)]),
            Views.Blank(),
            Views.InfoPointsPanel("Good to know",
            [
                BackupText.FilesNotIncluded,
                "To check it later, run sha256sum -c SHA256SUMS in its folder.",
            ]),
        };

        if (result.Warnings.Count > 0) parts.Add(Views.AttentionPanel("Keep in mind", result.Warnings, severe: false));

        DatabaseTaskPage.Show(shell, [.. parts]);
    }
}
