using Builder.Backups;
using Builder.Backups.Models;
using Builder.Backups.Services;
using Builder.SystemCheck;
using Builder.UI.Shell.Input;
using Builder.UI.Shell.Screens.Components;
using Builder.UI.Shell.Sidebar;
using Builder.UI.Theming;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace Builder.UI.Shell.Screens;

// What the backup and the upgrade have in common: choosing a database, progress and the last page.
internal static class DatabaseTaskPage
{
    // Step and fact names the database tools share
    public const string DatabaseStep = "Database";
    public const string DoneStep = "Done";
    public const string StackFact = "Stack";
    public const string RegularFact = "Regular backups";
    public const string FolderFact = "Folder";

    // Null when the user pressed Esc. A stopped database is listed either way, so a broken one is not
    // mistaken for a missing one, and can only be chosen when whenStopped says what still works.
    public static AlexandriaDatabase? Choose(Shell shell, ShellTask task, string title, string[] notes, ISystemChecker checker,
        IBackupDocker docker, string? whenStopped = null)
    {
        shell.SetMain(() => new Rows(
            Views.Heading(title),
            new Markup($"[bold {Theme.Active.Ac}]{Views.SpinnerFrame()}[/] Looking for Alexandria databases…")), [], animated: true);

        var databases = shell.RunResponsive(() =>
        {
            if (checker.GetDockerContextError() is { } contextError) throw new BackupException(contextError);

            return docker.FindDatabases(shell.Context.Cancellation.Token);
        });

        if (databases.Count == 0) throw new BackupException("No Alexandria database was found in Docker.");

        var choice = Widgets.AskSingleSelect(
            shell,
            Views.Heading(title, notes),
            "Which database?",
            databases,
            BackupText.Describe,
            detailFor: database => Detail(database, whenStopped));

        if (choice is null)
        {
            shell.TakeEscape();

            return null;
        }

        task.Fact(StackFact, choice.Project);
        task.Fact("Database", choice.Running ? "Running" : "Stopped", choice.Running ? StatTone.Normal : StatTone.Warning);

        if (!choice.Running && whenStopped is null) throw new BackupException($"The database of {choice.Project} is not running. Start it first.");

        return choice;
    }

    private static IRenderable Detail(AlexandriaDatabase database, string? whenStopped)
    {
        var facts = Views.Facts([("Container", database.ContainerName), ("Folder", database.Folder)]);

        if (database.Running) return facts;

        return new Rows(facts, Views.Blank(), Views.Note(whenStopped ?? "Not running, so this cannot be done. Start the database first."));
    }

    public static TResult RunStages<TStage, TResult>(Shell shell, IRenderable heading, Func<TStage, string> describe, Func<Action<TStage>, TResult> work)
        where TStage : struct, Enum
    {
        var stages = Enum.GetValues<TStage>();
        var width = stages.Max(stage => describe(stage).Length);
        var current = 0;

        // The frame timer rebuilds this page off the screen's thread while the work runs
        shell.SetMain(() => new Rows(
            heading,
            Views.CheckRows(stages.Select((stage, index) => Row(describe(stage), index, Volatile.Read(ref current))), width)), [], animated: true);

        return shell.RunResponsive(() => work(stage => Volatile.Write(ref current, Array.IndexOf(stages, stage))));
    }

    public static void Show(Shell shell, params IRenderable[] parts)
    {
        shell.SetMain(new Rows(parts), [new KeyHint("Enter", "back")]);
        Widgets.WaitForEnter(shell);
        shell.TakeEscape();
    }

    private static CheckRow Row(string label, int index, int current)
    {
        var state = CheckState.Pending;

        if (index < current) state = CheckState.Passed;
        if (index == current) state = CheckState.Running;

        return new CheckRow { Label = label, State = state };
    }
}
