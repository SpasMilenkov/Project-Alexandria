using System.Globalization;
using Builder.Backups;
using Builder.Backups.Schedule;
using Builder.UI.Shell.Screens.Components;
using Spectre.Console;
using Spectre.Console.Rendering;

namespace Builder.UI.Shell.Screens;

// When a stack's regular backups run by themselves: offered right after setup, and later from the
// same welcome entry for a stack that already has backups.
public static class BackupScheduleScreen
{
    private const string Title = "Schedule regular backups";
    private const string Daily = "Back up every day";
    private const string NotNow = "Not now";
    private const string ChangeTime = "Change the time";
    private const string TurnOff = "Turn the schedule off";
    private const string Keep = "Leave it as it is";

    private static readonly TimeOnly DefaultTime = new(3, 0);

    public static void Run(Shell shell, BackupSchedule schedule, string project)
    {
        try
        {
            var token = shell.Context.Cancellation.Token;

            if (!shell.RunResponsive(() => schedule.Available(token)))
            {
                ShowCron(shell, schedule, project);

                return;
            }

            var current = shell.RunResponsive(() => schedule.Read(project, token));
            var choice = current is null
                ? BackupInputs.Choose(shell, Views.Heading(Title, project, "Nothing takes full or incremental backups yet unless you start them."),
                    "Back up automatically?", [Daily, NotNow], Describe)
                : BackupInputs.Choose(shell, Views.Heading(Title, project, Describe(current)), "What would you like to do?",
                    [ChangeTime, TurnOff, Keep], Describe);

            if (choice is Daily or ChangeTime) Install(shell, schedule, project, current?.Time ?? DefaultTime);

            if (choice is TurnOff)
            {
                shell.RunResponsive(() =>
                {
                    schedule.Remove(project, token);

                    return true;
                });
                DatabaseTaskPage.Show(shell, Views.Heading(Title, project),
                    Views.SuccessPanel("The schedule is off", "Backups are taken only when you start them. Every change still reaches the backups."));
            }
        }
        catch (Exception error) when (BackupException.Explains(error))
        {
            DatabaseTaskPage.Show(shell, Views.Heading(Title, project), Views.ErrorPanel("The schedule was not changed", Markup.Escape(error.Message)));
        }
    }

    private static string Describe(string choice) => choice switch
    {
        Daily => "A full backup once a week and an incremental one on the other days, at a time you choose.",
        NotNow => "You can schedule backups later from Set up regular backups on the welcome screen.",
        ChangeTime => "Backups keep their weekly full and daily incremental rhythm at the new time.",
        TurnOff => "Backups are then taken only when you start them.",
        _ => "Nothing changes.",
    };

    private static string Describe(ScheduledBackup current)
    {
        var text = $"Backs up every day at {Format(current.Time)}.";

        return current.NextRun is { } next ? $"{text} Next run: {next}." : text;
    }

    private static void Install(Shell shell, BackupSchedule schedule, string project, TimeOnly initial)
    {
        string[] notes = ["Use a time the machine is usually on and quiet. If it is off then, the backup runs when it starts."];
        var input = BackupInputs.Text(shell, Title, notes, "Time of day", "24-hour clock, for example 03:00", ScheduleUnits.ValidateTime,
            initial: Format(initial));

        if (input is null || ScheduleUnits.ParseTime(input) is not { } time) return;

        var token = shell.Context.Cancellation.Token;
        var warnings = shell.RunResponsive(() => schedule.Install(project, time, token));
        var current = shell.RunResponsive(() => schedule.Read(project, token));
        var facts = new List<(string Label, string Value)> { ("Every day at", Format(time)) };

        if (current?.NextRun is { } next) facts.Add(("Next run", next));

        facts.Add(("Runs", string.Join(' ', schedule.Command)));

        var parts = new List<IRenderable>
        {
            Views.Heading(Title, project),
            Views.SuccessPanel("Backups are scheduled", "Once a week a full backup, on the other days an incremental one."),
            Views.Facts(facts),
            Views.Blank(),
            Views.InfoPointsPanel("Good to know",
            [
                "If the machine is off at that time, the backup runs when it starts again, and a failed one is tried again after 10 minutes.",
                "To read what each run did: " + schedule.LogCommand(project),
                "The schedule starts the Builder from where it is now. If you move or delete it, schedule backups again.",
            ]),
        };

        if (warnings.Count > 0) parts.Add(Views.AttentionPanel("Keep in mind", warnings, severe: false));

        DatabaseTaskPage.Show(shell, [.. parts]);
    }

    // Without systemd there is nothing that catches up on a missed time, so it is left to the user.
    private static void ShowCron(Shell shell, BackupSchedule schedule, string project) =>
        DatabaseTaskPage.Show(shell,
            Views.Heading(Title, project, "This machine has no systemd user session, so the Builder cannot schedule backups itself."),
            Views.Note("Add this line with crontab -e to back up every day at 03:00:"),
            Views.Highlight(ScheduleUnits.CronLine(project, schedule.Command, DefaultTime)),
            Views.Blank(),
            Views.WarningPanel("cron skips a time the machine was off, so a machine that is often off then can go days without a backup."));

    private static string Format(TimeOnly time) => time.ToString("HH:mm", CultureInfo.InvariantCulture);
}
