using Builder.Backups.Models;
using Builder.Backups.PgBackRest.Models;
using Builder.Backups.Services;
using Builder.SystemCheck;
using Builder.UI.Shell.Input;
using Builder.UI.Shell.Screens.Components;
using Builder.UI.Shell.Sidebar;
using Builder.Upgrades;
using Builder.Upgrades.Models;
using Builder.Upgrades.Services;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace Builder.UI.Shell.Screens;

// The Postgres upgrade opened from the entry screen, for any Alexandria stack Docker knows.
public static class DatabaseUpgradeScreen
{
    private const string Title = "Upgrade the database";
    private const string Start = "Upgrade now";
    private const string MoveNow = "Move them now";
    private const string Leave = "Go back";

    private const string ConfirmStep = "Confirm";
    private const string UpgradeStep = "Upgrade";
    private const string MoveStep = "Move backups";

    public static void Run(Shell shell, ISystemChecker checker, IBackupDocker docker, DatabaseUpgrade upgrade)
    {
        using var task = shell.BeginTask(Title, [DatabaseTaskPage.DatabaseStep, ConfirmStep, UpgradeStep, DatabaseTaskPage.DoneStep]);

        try
        {
            string[] notes = ["Moves the database to the Postgres version that Alexandria's updated source asks for."];

            if (DatabaseTaskPage.Choose(shell, task, Title, notes, checker, docker) is not { } database) return;

            // An upgrade that could not take the regular backups along is finished from here.
            if (shell.RunResponsive(() => upgrade.PendingBackups(database, shell.Context.Cancellation.Token)) is { } pending)
            {
                task.Steps([DatabaseTaskPage.DatabaseStep, MoveStep, DatabaseTaskPage.DoneStep]);
                task.Fact(DatabaseTaskPage.RegularFact, "Not moved yet", StatTone.Warning);
                task.Step(MoveStep);
                MoveBackups(shell, task, upgrade, database, pending);

                return;
            }

            task.Step(ConfirmStep);

            if (!Confirm(shell, database)) return;

            task.Step(UpgradeStep);

            var result = Upgrade(shell, upgrade, database);

            task.Fact("Postgres", $"{result.FromVersion} → {result.ToVersion}");
            task.Step(DatabaseTaskPage.DoneStep);

            var parts = new List<IRenderable>
            {
                Views.Heading(Title, database.Project),
                Views.SuccessPanel("Database upgraded", Markup.Escape(UpgradeText.Summary(result))),
                Views.Facts([("Backup", result.BackupFolder)]),
                Views.Blank(),
                Views.InfoPointsPanel("Good to know", [UpgradeText.OldVolume(result)]),
            };

            if (result.Warnings.Count > 0) parts.Add(Views.AttentionPanel("Keep in mind", result.Warnings, severe: false));

            DatabaseTaskPage.Show(shell, [.. parts]);
        }
        catch (Exception error) when (UpgradeException.Explains(error))
        {
            DatabaseTaskPage.Show(shell, Views.Heading(Title), Views.ErrorPanel("The upgrade did not finish", Markup.Escape(error.Message)));
        }
        finally
        {
            if (!shell.Context.Cancellation.IsCancellationRequested) shell.Context.CancelledMessage = null;
        }
    }

    private static bool Confirm(Shell shell, AlexandriaDatabase database)
    {
        var choice = Widgets.AskSingleSelect(
            shell,
            Views.Heading(Title,
                $"{database.Project} is stopped while its data is moved, so let uploads finish first.",
                "A tested backup is made before anything changes, and the old database is kept."),
            "Ready?",
            [Start, Leave],
            option => option);
        shell.TakeEscape();

        return choice == Start;
    }

    private static void MoveBackups(Shell shell, ShellTask task, DatabaseUpgrade upgrade, AlexandriaDatabase database, BackupSettings settings)
    {
        var heading = Views.Heading(Title, database.Project);
        var choice = Widgets.AskSingleSelect(shell, Views.Heading(Title, database.Project, UpgradeText.BackupsBehind), "Move them now?",
            [MoveNow, Leave], option => option);
        shell.TakeEscape();

        if (choice != MoveNow) return;

        var context = shell.Context;
        context.CancelledMessage = "Moving regular backups was cancelled. " + UpgradeText.TryMoveAgain;

        try
        {
            var result = DatabaseTaskPage.RunStages<BackupMoveStage, RegularBackupResult>(shell, heading, UpgradeText.Describe, onStage =>
            {
                // After Ctrl+C this page is gone, so the outcome has to be told on the way out.
                var moved = upgrade.MoveBackups(database, settings, onStage, context.Cancellation.Token);
                context.CancelledMessage = UpgradeText.Moved(moved);

                return moved;
            });

            task.Fact(DatabaseTaskPage.RegularFact, "Moved");
            task.Step(DatabaseTaskPage.DoneStep);

            var moved = Views.SuccessPanel("Regular backups moved", Markup.Escape(UpgradeText.Moved(result)));

            if (result.Warnings.Count > 0)
            {
                DatabaseTaskPage.Show(shell, heading, moved, Views.Blank(), Views.AttentionPanel("Keep in mind", result.Warnings, severe: false));
            }
            else
            {
                DatabaseTaskPage.Show(shell, heading, moved);
            }
        }
        catch (Exception error) when (UpgradeException.Explains(error))
        {
            DatabaseTaskPage.Show(shell, heading,
                Views.ErrorPanel("Regular backups did not move", Markup.Escape($"{error.Message} {UpgradeText.TryMoveAgain}")));
        }
    }

    private static UpgradeResult Upgrade(Shell shell, DatabaseUpgrade upgrade, AlexandriaDatabase database)
    {
        var context = shell.Context;
        context.CancelledMessage = "Upgrade cancelled. The previous database is running again.";

        return DatabaseTaskPage.RunStages<UpgradeStage, UpgradeResult>(shell, Views.Heading(Title, database.Project), UpgradeText.Describe, onStage =>
        {
            // After Ctrl+C this page is gone, so the outcome has to be told on the way out.
            try
            {
                var finished = upgrade.Run(database, onStage, context.Cancellation.Token);
                context.CancelledMessage = string.Join(" ", [UpgradeText.Summary(finished), .. finished.Warnings]);

                return finished;
            }
            catch (UpgradeException error)
            {
                context.CancelledMessage = error.Message;

                throw;
            }
        });
    }
}
