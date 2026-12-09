using Builder.Backups;
using Builder.Backups.Files;
using Builder.Backups.Models;
using Builder.Backups.Services;
using Builder.SystemCheck;
using Builder.UI.Shell.Input;
using Builder.UI.Shell.Screens.Components;
using Builder.Workflow;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace Builder.UI.Shell.Screens;

// The backup opened from the entry screen. It works on any Alexandria stack Docker knows, so it
// needs no settings folder and changes no installation.
public static class DatabaseBackupScreen
{
    private const string Title = "Back up the database";

    public static void Run(Shell shell, ISystemChecker checker, IBackupDocker docker, BackupFolders folders, TimeProvider time)
    {
        try
        {
            string[] notes = ["Alexandria can stay in use while the backup is made.", BackupText.FilesNotIncluded];

            if (DatabaseTaskPage.Choose(shell, Title, notes, checker, docker) is not { } database) return;

            if (AskName(shell) is not { } name) return;

            if (AskFolder(shell, folders) is not { } folder) return;

            ShowResult(shell, database, BackUp(shell, new DatabaseBackup(docker, folders, time), database, name, folder));
        }
        catch (Exception error) when (BackupException.Explains(error))
        {
            DatabaseTaskPage.Show(shell, Views.Heading(Title), Views.ErrorPanel("No backup was made", Markup.Escape(error.Message)));
        }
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
