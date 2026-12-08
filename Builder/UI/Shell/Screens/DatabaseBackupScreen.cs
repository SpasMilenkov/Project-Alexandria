using Builder.Backups;
using Builder.Backups.Files;
using Builder.Backups.Models;
using Builder.Backups.Services;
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

    private static readonly BackupStage[] Stages = Enum.GetValues<BackupStage>();

    private static readonly int StageWidth = Stages.Max(stage => BackupText.Describe(stage).Length);

    public static void Run(Shell shell, ISystemChecker checker, IBackupDocker docker, BackupFolders folders, TimeProvider time)
    {
        try
        {
            if (ChooseDatabase(shell, Find(shell, checker, docker)) is not { } database) return;

            if (AskName(shell) is not { } name) return;

            if (AskFolder(shell, folders) is not { } folder) return;

            ShowResult(shell, database, BackUp(shell, new DatabaseBackup(docker, folders, time), database, name, folder));
        }
        catch (Exception error) when (BackupException.Explains(error))
        {
            Show(shell, Views.Heading(Title), Views.ErrorPanel("No backup was made", Markup.Escape(error.Message)));
        }
    }

    private static IReadOnlyList<AlexandriaDatabase> Find(Shell shell, ISystemChecker checker, IBackupDocker docker)
    {
        shell.SetMain(() => new Rows(
            Views.Heading(Title),
            new Markup($"[bold {Theme.Active.Ac}]{Views.SpinnerFrame()}[/] Looking for Alexandria databases…")), [], animated: true);

        var databases = shell.RunResponsive(() =>
        {
            if (checker.GetDockerContextError() is { } contextError) throw new BackupException(contextError);

            return docker.FindDatabases(shell.Context.Cancellation.Token);
        });

        if (databases.Count == 0) throw new BackupException("No Alexandria database was found in Docker.");

        return databases;
    }

    private static AlexandriaDatabase? ChooseDatabase(Shell shell, IReadOnlyList<AlexandriaDatabase> databases)
    {
        var choice = Widgets.AskSingleSelect(
            shell,
            Views.Heading(Title, "Alexandria can stay in use while the backup is made.", BackupText.FilesNotIncluded),
            "Which database?",
            databases,
            BackupText.Describe,
            detailFor: database => Views.Facts([("Container", database.ContainerName), ("Folder", database.Folder)]));

        if (choice is null)
        {
            shell.TakeEscape();

            return null;
        }

        if (!choice.Running) throw new BackupException($"The database of {choice.Project} is not running. Start it first.");

        return choice;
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

    private static BackupResult BackUp(Shell shell, DatabaseBackup backup, AlexandriaDatabase database, string name, string folder)
    {
        var current = (int)BackupStage.Preparing;

        // The frame timer rebuilds this page off the screen's thread while the backup runs
        shell.SetMain(() => new Rows(
            Views.Heading(Title, database.Project),
            Views.CheckRows(Stages.Select(stage => Row(stage, (BackupStage)Volatile.Read(ref current))), StageWidth)), [], animated: true);

        return shell.RunResponsive(() => backup.Run(database, name, folder,
            stage => Volatile.Write(ref current, (int)stage), shell.Context.Cancellation.Token));
    }

    private static CheckRow Row(BackupStage stage, BackupStage current)
    {
        var state = CheckState.Pending;

        if (stage < current) state = CheckState.Passed;
        if (stage == current) state = CheckState.Running;

        return new CheckRow { Label = BackupText.Describe(stage), State = state };
    }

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

        Show(shell, [.. parts]);
    }

    private static void Show(Shell shell, params IRenderable[] parts)
    {
        shell.SetMain(new Rows(parts), [new KeyHint("Enter", "back")]);
        Widgets.WaitForEnter(shell);
        shell.TakeEscape();
    }
}
