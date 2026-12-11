using System.Diagnostics;
using AwesomeAssertions;
using Builder.Backups.Schedule;
using Builder.Common;

namespace Builder.Tests.Backups.Schedule;

public sealed class BackupScheduleTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("builder-schedule-").FullName;
    private readonly List<string> _commands = [];
    private readonly Dictionary<string, ProcessResult> _answers = new(StringComparer.Ordinal);

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void Install_writesBothUnitsAndStartsTheTimer()
    {
        _answers["loginctl show-user"] = new ProcessResult(0, "yes\n", string.Empty);

        var warnings = Schedule().Install("dev", new TimeOnly(3, 0), CancellationToken.None);

        warnings.Should().BeEmpty();
        File.ReadAllText(Path.Combine(_folder, "alexandria-backup-dev.service")).Should().Contain("\"/opt/Builder\" \"--backup\"");
        File.ReadAllText(Path.Combine(_folder, "alexandria-backup-dev.timer")).Should().Contain("OnCalendar=*-*-* 03:00:00");
        _commands.Should().StartWith(
        [
            "systemctl --user daemon-reload",
            "systemctl --user enable alexandria-backup-dev.timer",
            "systemctl --user restart alexandria-backup-dev.timer",
        ]);
        _commands.Should().NotContain("loginctl enable-linger");
    }

    // Without lingering, the user's timers stop at logout and backups would quietly not happen
    [Fact]
    public void Install_lingeringRefused_saysBackupsNeedTheUserLoggedIn()
    {
        _answers["loginctl show-user"] = new ProcessResult(0, "no\n", string.Empty);
        _answers["loginctl enable-linger"] = new ProcessResult(1, string.Empty, "Access denied");

        var warnings = Schedule().Install("dev", new TimeOnly(3, 0), CancellationToken.None);

        warnings.Should().ContainSingle().Which.Should().Contain("sudo loginctl enable-linger");
    }

    [Fact]
    public void Read_installedTimer_givesItsTimeAndNextRun()
    {
        _answers["loginctl show-user"] = new ProcessResult(0, "yes\n", string.Empty);
        _answers["systemctl --user show"] = new ProcessResult(0, "Sat 2026-12-12 03:00:00 CET\n", string.Empty);
        var schedule = Schedule();
        schedule.Install("dev", new TimeOnly(3, 0), CancellationToken.None);

        schedule.Read("dev", CancellationToken.None).Should().Be(new ScheduledBackup
        {
            Time = new TimeOnly(3, 0),
            NextRun = "Sat 2026-12-12 03:00:00 CET",
            Starts = "/opt/Builder",
            Target = ScheduleTarget.ThisBuilder,
        });
        schedule.Read("local", CancellationToken.None).Should().BeNull();
    }

    // A downloaded release that was deleted leaves every run failing before it can report anything
    [Fact]
    public void Read_scheduledBuilderDeleted_isMissing()
    {
        _answers["loginctl show-user"] = new ProcessResult(0, "yes\n", string.Empty);
        var gone = Path.Combine(_folder, "Builder-0.3");
        Schedule([gone]).Install("dev", new TimeOnly(3, 0), CancellationToken.None);

        var current = Schedule().Read("dev", CancellationToken.None);

        current!.Target.Should().Be(ScheduleTarget.Missing);
        current.Starts.Should().Be(gone);
    }

    [Fact]
    public void Read_anotherBuilderThatExists_isOtherBuilder()
    {
        _answers["loginctl show-user"] = new ProcessResult(0, "yes\n", string.Empty);
        var other = Path.Combine(_folder, "Builder-0.3");
        File.WriteAllText(other, string.Empty);
        Schedule([other]).Install("dev", new TimeOnly(3, 0), CancellationToken.None);

        Schedule().Read("dev", CancellationToken.None)!.Target.Should().Be(ScheduleTarget.OtherBuilder);
    }

    [Fact]
    public void Install_fromThisBuilder_pointsAMissingScheduleBackAtIt()
    {
        _answers["loginctl show-user"] = new ProcessResult(0, "yes\n", string.Empty);
        Schedule([Path.Combine(_folder, "Builder-0.3")]).Install("dev", new TimeOnly(4, 30), CancellationToken.None);
        var schedule = Schedule();

        schedule.Install("dev", schedule.Read("dev", CancellationToken.None)!.Time, CancellationToken.None);

        schedule.Read("dev", CancellationToken.None).Should().Match<ScheduledBackup>(current =>
            current.Target == ScheduleTarget.ThisBuilder && current.Time == new TimeOnly(4, 30));
    }

    [Fact]
    public void Remove_stopsTheTimerAndDeletesTheUnits()
    {
        _answers["loginctl show-user"] = new ProcessResult(0, "yes\n", string.Empty);
        var schedule = Schedule();
        schedule.Install("dev", new TimeOnly(3, 0), CancellationToken.None);

        schedule.Remove("dev", CancellationToken.None);

        Directory.GetFiles(_folder).Should().BeEmpty();
        _commands.Should().Contain("systemctl --user disable --now alexandria-backup-dev.timer");
    }

    private BackupSchedule Schedule(IReadOnlyList<string>? command = null) => new(new Runner(this), _folder, command ?? ["/opt/Builder"]);

    private sealed class Runner(BackupScheduleTests test) : IProcessRunner
    {
        public ProcessResult Run(ProcessStartInfo startInfo, TimeSpan timeout, CancellationToken cancellationToken,
            Action<string>? onStandardOutput = null, Action<string>? onStandardError = null, bool captureOutput = true)
        {
            var command = string.Join(' ', [startInfo.FileName, .. startInfo.ArgumentList]);
            test._commands.Add(command);

            var answer = test._answers.FirstOrDefault(pair => command.StartsWith(pair.Key, StringComparison.Ordinal)).Value;

            return answer ?? new ProcessResult(0, string.Empty, string.Empty);
        }
    }
}
