using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Builder.Backups.Schedule;

// The systemd units and the cron line that run one stack's scheduled backup.
internal static partial class ScheduleUnits
{
    public static string UnitName(string project) => "alexandria-backup-" + project;

    // One daily run decides between full and incremental, so two timers can never start at once,
    // as they would after the machine was off over both their times.
    public static IReadOnlyList<string> Arguments(string project) =>
        ["--backup", "database", "--type", "auto", "--project", project];

    // A run caught up right after boot can come before Docker and the stack are up, so a failed
    // run is retried a few times instead of waiting a day.
    public static string Service(string project, IReadOnlyList<string> command) =>
        $"""
        [Unit]
        Description=Alexandria database backup ({project})
        StartLimitIntervalSec=2h
        StartLimitBurst=4

        [Service]
        Type=oneshot
        ExecStart={string.Join(' ', command.Concat(Arguments(project)).Select(Quote))}
        Restart=on-failure
        RestartSec=10min

        """;

    // Persistent runs a time missed while the machine was off as soon as it is back.
    public static string Timer(string project, TimeOnly time) =>
        $"""
        [Unit]
        Description=Daily Alexandria database backup ({project})

        [Timer]
        OnCalendar=*-*-* {time.ToString("HH:mm", CultureInfo.InvariantCulture)}:00
        Persistent=true
        RandomizedDelaySec=15min

        [Install]
        WantedBy=timers.target

        """;

    public static string CronLine(string project, IReadOnlyList<string> command, TimeOnly time) =>
        $"{time.Minute} {time.Hour} * * * " + string.Join(' ', command.Concat(Arguments(project)).Select(ShellQuote));

    public static TimeOnly? ReadTime(string timer)
    {
        var match = CalendarLine().Match(timer);

        if (!match.Success) return null;

        return new TimeOnly(int.Parse(match.Groups["hour"].Value, CultureInfo.InvariantCulture),
            int.Parse(match.Groups["minute"].Value, CultureInfo.InvariantCulture));
    }

    // The Builder command a service starts, without the backup arguments. Null when the unit was
    // changed by hand, since then there is no telling which part is the Builder.
    public static IReadOnlyList<string>? ReadCommand(string project, string service)
    {
        var match = ExecStartLine().Match(service);

        if (!match.Success || Unquote(match.Groups["line"].Value) is not { } arguments) return null;

        var backup = Arguments(project);
        var builder = arguments.Count - backup.Count;

        if (builder < 1 || !arguments.Skip(builder).SequenceEqual(backup, StringComparer.Ordinal)) return null;

        return arguments[..builder];
    }

    public static string? ValidateTime(string value) =>
        ParseTime(value) is null ? "Enter a time from 00:00 to 23:59, for example 03:00." : null;

    public static TimeOnly? ParseTime(string value) =>
        TimeOnly.TryParseExact(value.Trim(), ["H:mm", "HH:mm"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)
            ? time
            : null;

    // systemd reads % as a specifier and $ as a variable, even inside quotes.
    private static string Quote(string argument)
    {
        var quoted = new StringBuilder("\"");

        foreach (var character in argument)
        {
            quoted.Append(character switch
            {
                '\\' => "\\\\",
                '"' => "\\\"",
                '%' => "%%",
                '$' => "$$",
                _ => character.ToString(),
            });
        }

        return quoted.Append('"').ToString();
    }

    // Reads back only what Quote writes: double-quoted arguments separated by spaces.
    private static List<string>? Unquote(string line)
    {
        var arguments = new List<string>();
        var index = 0;

        while (index < line.Length)
        {
            if (line[index] == ' ')
            {
                index++;

                continue;
            }

            if (line[index] != '"') return null;

            var argument = new StringBuilder();
            index++;

            while (index < line.Length && line[index] != '"')
            {
                var character = line[index];
                var escaped = index + 1 < line.Length &&
                    (character == '\\' || (character is '%' or '$' && line[index + 1] == character));

                argument.Append(escaped ? line[index + 1] : character);
                index += escaped ? 2 : 1;
            }

            if (index >= line.Length) return null;

            arguments.Add(argument.ToString());
            index++;
        }

        return arguments;
    }

    // cron runs the line through sh, which treats % as a line break unless escaped.
    private static string ShellQuote(string argument) =>
        "'" + argument.Replace("'", "'\\''", StringComparison.Ordinal).Replace("%", "\\%", StringComparison.Ordinal) + "'";

    [GeneratedRegex(@"(?m)^OnCalendar=\*-\*-\* (?<hour>[0-9]{2}):(?<minute>[0-9]{2}):00$")]
    private static partial Regex CalendarLine();

    [GeneratedRegex(@"(?m)^ExecStart=(?<line>[^\r\n]*)")]
    private static partial Regex ExecStartLine();
}
