using Builder.Backups.Models;
using Builder.Backups.Services;
using Builder.SystemCheck;
using Builder.UI.Shell.Input;
using Builder.UI.Shell.Screens.Components;
using Builder.Upgrades;
using Builder.Upgrades.Models;
using Builder.Upgrades.Services;
using Spectre.Console;

namespace Builder.UI.Shell.Screens;

// The Postgres upgrade opened from the entry screen, for any Alexandria stack Docker knows.
public static class DatabaseUpgradeScreen
{
    private const string Title = "Upgrade the database";
    private const string Start = "Upgrade now";
    private const string Leave = "Go back";

    public static void Run(Shell shell, ISystemChecker checker, IBackupDocker docker, DatabaseUpgrade upgrade)
    {
        try
        {
            string[] notes = ["Moves the database to the Postgres version that Alexandria's updated source asks for."];

            if (DatabaseTaskPage.Choose(shell, Title, notes, checker, docker) is not { } database || !Confirm(shell, database)) return;

            var result = Upgrade(shell, upgrade, database);

            DatabaseTaskPage.Show(shell,
                Views.Heading(Title, database.Project),
                Views.SuccessPanel("Database upgraded", Markup.Escape(UpgradeText.Summary(result))),
                Views.Facts([("Backup", result.BackupFolder)]),
                Views.Blank(),
                Views.InfoPointsPanel("Good to know", [UpgradeText.OldVolume(result)]));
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
                context.CancelledMessage = UpgradeText.Summary(finished);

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
