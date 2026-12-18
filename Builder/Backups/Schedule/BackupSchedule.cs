using System.Diagnostics;
using Builder.Common;

namespace Builder.Backups.Schedule;

// Runs each stack's backup daily through a systemd timer of the user's own, so no sudo is needed and
// the backup runs with the same Docker access as the Builder.
public sealed class BackupSchedule(IProcessRunner runner, string? unitFolder = null, IReadOnlyList<string>? command = null)
{
    private const UnixFileMode UnitFileMode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead;

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    private readonly string _unitFolder = unitFolder ?? DefaultUnitFolder();

    // What the timer starts: the Builder that is running now, wherever it was built or copied to.
    public IReadOnlyList<string> Command { get; } = command ?? CurrentCommand();

    // False without systemd, or without a user manager to talk to, such as in a container.
    public bool Available(CancellationToken cancellationToken) => Systemctl(["show-environment"], cancellationToken).Succeeded;

    public ScheduledBackup? Read(string project, CancellationToken cancellationToken)
    {
        var timer = TimerPath(project);

        if (!File.Exists(timer) || ScheduleUnits.ReadTime(File.ReadAllText(timer)) is not { } time) return null;

        var next = Systemctl(["show", Unit(project, ".timer"), "--property=NextElapseUSecRealtime", "--value"], cancellationToken);
        var nextRun = next.Succeeded ? next.StandardOutput.Trim() : string.Empty;

        var service = ServicePath(project);
        var starts = File.Exists(service) ? ScheduleUnits.ReadCommand(project, File.ReadAllText(service)) : null;

        return new ScheduledBackup
        {
            Time = time,
            NextRun = nextRun.Length > 0 && nextRun != "n/a" ? nextRun : null,
            Starts = starts is null ? null : string.Join(' ', starts),
            Target = Compare(starts),
        };
    }

    // A release copied over the old one keeps working; one kept under a new name, or a Builder
    // run once from a download folder and then deleted, leaves the timer pointing at nothing.
    private ScheduleTarget Compare(IReadOnlyList<string>? starts)
    {
        if (starts is null || starts.SequenceEqual(Command, StringComparer.Ordinal)) return ScheduleTarget.ThisBuilder;

        if (starts.Any(part => Path.IsPathRooted(part) && !File.Exists(part))) return ScheduleTarget.Missing;

        return ScheduleTarget.OtherBuilder;
    }

    // Also replaces an existing schedule, which then starts this Builder. The warnings say what still keeps backups from running.
    public IReadOnlyList<string> Install(string project, TimeOnly time, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(_unitFolder);
        ProtectedFile.WriteAtomic(ServicePath(project), ScheduleUnits.Service(project, Command), UnitFileMode);
        ProtectedFile.WriteAtomic(TimerPath(project), ScheduleUnits.Timer(project, time), UnitFileMode);

        Require(Systemctl(["daemon-reload"], cancellationToken), "systemd did not read the schedule.");
        Require(Systemctl(["enable", Unit(project, ".timer")], cancellationToken), "systemd did not turn the schedule on.");

        // A restart, so a changed time counts from now instead of from the old one.
        Require(Systemctl(["restart", Unit(project, ".timer")], cancellationToken), "systemd did not start the schedule.");

        return KeepRunningLoggedOut(cancellationToken);
    }

    public void Remove(string project, CancellationToken cancellationToken)
    {
        Require(Systemctl(["disable", "--now", Unit(project, ".timer")], cancellationToken), "systemd did not turn the schedule off.");
        File.Delete(TimerPath(project));
        File.Delete(ServicePath(project));
        Require(Systemctl(["daemon-reload"], cancellationToken), "systemd did not forget the schedule.");
    }

    // Stopped without being turned off, so a restart of the machine brings it back even if nothing else does.
    public void Pause(string project, CancellationToken cancellationToken) =>
        Require(Systemctl(["stop", Unit(project, ".timer")], cancellationToken), "systemd did not pause the schedule.");

    public void Resume(string project, CancellationToken cancellationToken) =>
        Require(Systemctl(["start", Unit(project, ".timer")], cancellationToken), "systemd did not start the schedule again.");

    // systemctl answers with an error code for anything but a running unit, so only its word counts.
    public bool IsRunning(string project, CancellationToken cancellationToken) =>
        Systemctl(["is-active", Unit(project, ".service")], cancellationToken).StandardOutput.Trim() is "active" or "activating";

    // The same schedule for another copy of the Builder.
    public BackupSchedule For(string builder) => new(runner, _unitFolder, [builder]);

    public string LogCommand(string project) => $"journalctl --user --unit {Unit(project, ".service")}";

    // A user's timers stop at logout unless lingering is on. Turning it on for yourself needs no
    // sudo under systemd's default policy, but a stricter one can refuse.
    private List<string> KeepRunningLoggedOut(CancellationToken cancellationToken)
    {
        var user = Environment.UserName;
        var linger = Loginctl(["show-user", user, "--property=Linger", "--value"], cancellationToken);

        if (linger.Succeeded && linger.StandardOutput.Trim() == "yes") return [];

        if (Loginctl(["enable-linger"], cancellationToken).Succeeded) return [];

        return [$"Backups run only while {user} is logged in. To run them anyway, ask an administrator to run: sudo loginctl enable-linger {user}"];
    }

    private static void Require(ProcessResult result, string problem)
    {
        if (result.Succeeded) return;

        var detail = result.TimedOut ? "It took too long to answer." : result.StandardError.Trim();

        throw new BackupException(detail.Length > 0 ? $"{problem} {detail}" : problem);
    }

    private ProcessResult Systemctl(IReadOnlyList<string> arguments, CancellationToken cancellationToken) =>
        Run("systemctl", ["--user", .. arguments], cancellationToken);

    private ProcessResult Loginctl(IReadOnlyList<string> arguments, CancellationToken cancellationToken) =>
        Run("loginctl", arguments, cancellationToken);

    private ProcessResult Run(string program, IReadOnlyList<string> arguments, CancellationToken cancellationToken)
    {
        var info = new ProcessStartInfo
        {
            FileName = program,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        try
        {
            return runner.Run(info, Timeout, cancellationToken);
        }
        catch (System.ComponentModel.Win32Exception error)
        {
            Trace.TraceInformation($"{program} could not be started: {error.Message}");

            return new ProcessResult(127, string.Empty, $"{program} is not installed.");
        }
    }

    private string ServicePath(string project) => Path.Combine(_unitFolder, Unit(project, ".service"));

    private string TimerPath(string project) => Path.Combine(_unitFolder, Unit(project, ".timer"));

    private static string Unit(string project, string suffix) => ScheduleUnits.UnitName(project) + suffix;

    private static string DefaultUnitFolder()
    {
        var config = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");

        if (string.IsNullOrEmpty(config)) config = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".config");

        return Path.Combine(config, "systemd", "user");
    }

    // Started through `dotnet Builder.dll`, the process is dotnet itself, which needs the assembly.
    private static IReadOnlyList<string> CurrentCommand()
    {
        var process = Environment.ProcessPath ?? throw new BackupException("The Builder could not tell where it runs from.");

        if (Path.GetFileNameWithoutExtension(process) != "dotnet") return [process];

        return [process, Path.Combine(AppContext.BaseDirectory, "Builder.dll")];
    }
}
