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
    private const string Repoint = "Point the schedule at this Builder";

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
                    "Back up automatically?", [Daily, NotNow], option => Describe(option, null))
                : BackupInputs.Choose(shell, Header(project, current), "What would you like to do?", Options(current.Target),
                    option => Describe(option, current));

            if (choice is Daily or ChangeTime) AskTime(shell, schedule, project, current?.Time ?? DefaultTime);

            if (choice is Repoint && current is not null) Install(shell, schedule, project, current.Time);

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

    // A missing Builder breaks every run, so fixing it comes first. Another copy that still exists
    // may be the one meant to run, so pointing away from it is offered last.
    private static IReadOnlyList<string> Options(ScheduleTarget target) => target switch
    {
        ScheduleTarget.Missing => [Repoint, ChangeTime, TurnOff, Keep],
        ScheduleTarget.OtherBuilder => [ChangeTime, TurnOff, Keep, Repoint],
        _ => [ChangeTime, TurnOff, Keep],
    };

    private static string Describe(string choice, ScheduledBackup? current)
    {
        var moves = current is not null && current.Target != ScheduleTarget.ThisBuilder;

        return choice switch
        {
            Daily => "A full backup once a week and an incremental one on the other days, at a time you choose.",
            NotNow => "You can schedule backups later from Set up regular backups on the welcome screen.",
            Repoint => "Keeps the time, and the schedule then starts the Builder you are using now.",
            ChangeTime when moves => "Backups keep their rhythm at the new time, and the schedule then starts the Builder you are using now.",
            ChangeTime => "Backups keep their weekly full and daily incremental rhythm at the new time.",
            TurnOff => "Backups are then taken only when you start them.",
            _ => "Nothing changes.",
        };
    }

    private static IRenderable Header(string project, ScheduledBackup current)
    {
        var text = $"Backs up every day at {Format(current.Time)}.";

        if (current.NextRun is { } next) text = $"{text} Next run: {next}.";

        var heading = Views.Heading(Title, project, text);

        return current.Target switch
        {
            ScheduleTarget.Missing => new Rows(heading,
                Views.WarningPanel($"The schedule starts a Builder that is no longer there, so every run fails: {current.Starts}"),
                Views.Blank()),
            ScheduleTarget.OtherBuilder => new Rows(heading,
                Views.Note($"It starts another copy of the Builder: {current.Starts}"),
                Views.Blank()),
            _ => heading,
        };
    }

    private static void AskTime(Shell shell, BackupSchedule schedule, string project, TimeOnly initial)
    {
        string[] notes = ["Use a time the machine is usually on and quiet. If it is off then, the backup runs when it starts."];
        var input = BackupInputs.Text(shell, Title, notes, "Time of day", "24-hour clock, for example 03:00", ScheduleUnits.ValidateTime,
            initial: Format(initial));

        if (input is null || ScheduleUnits.ParseTime(input) is not { } time) return;

        Install(shell, schedule, project, time);
    }

    private static void Install(Shell shell, BackupSchedule schedule, string project, TimeOnly time)
    {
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
                "The schedule starts the Builder from where it is now. If you move it or keep a newer release under another name, open this screen from that one to point the schedule at it.",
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
