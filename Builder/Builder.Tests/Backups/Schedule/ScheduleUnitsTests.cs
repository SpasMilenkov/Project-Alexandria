using System.Diagnostics;
using AwesomeAssertions;
using Builder.Backups.Schedule;
using Builder.Common;

namespace Builder.Tests.Backups.Schedule;

public sealed class ScheduleUnitsTests
{
    // systemd would read %h as the home folder and $X as a variable, even inside quotes
    [Fact]
    public void Service_pathWithSpecialCharacters_isQuotedForSystemd()
    {
        var service = ScheduleUnits.Service("alexandria-local", ["/home/me/100% \"tools\"/Builder$1"]);

        service.Should().Contain("""ExecStart="/home/me/100%% \"tools\"/Builder$$1" "--backup" "database" "--type" "auto" "--project" "alexandria-local" """.TrimEnd());
    }

    [Fact]
    public void ReadCommand_writtenService_givesBackTheBuilderCommand()
    {
        string[] command = ["/usr/bin/dotnet", "/home/me/100% \"tools\"/Builder$1.dll"];

        ScheduleUnits.ReadCommand("dev", ScheduleUnits.Service("dev", command)).Should().Equal(command);
    }

    // An edited unit gives no telling which part is the Builder, so it is not judged at all
    [Theory]
    [InlineData("ExecStart=/opt/Builder --backup database --type auto --project dev")]
    [InlineData("ExecStart=\"/opt/Builder\" \"--backup\" \"database\" \"--type\" \"full\" \"--project\" \"dev\"")]
    [InlineData("ExecStart=\"/opt/Builder")]
    public void ReadCommand_editedService_isNull(string line) =>
        ScheduleUnits.ReadCommand("dev", "[Service]\n" + line + "\n").Should().BeNull();

    [Fact]
    public void Timer_writtenTime_isReadBack()
    {
        var timer = ScheduleUnits.Timer("alexandria-local", new TimeOnly(4, 5));

        timer.Should().Contain("OnCalendar=*-*-* 04:05:00").And.Contain("Persistent=true");
        ScheduleUnits.ReadTime(timer).Should().Be(new TimeOnly(4, 5));
    }

    [Fact]
    public void CronLine_quotesForTheShellAndEscapesPercent() =>
        ScheduleUnits.CronLine("dev", ["/opt/it's 100%/Builder"], new TimeOnly(3, 30))
            .Should().Be("""30 3 * * * '/opt/it'\''s 100\%/Builder' '--backup' 'database' '--type' 'auto' '--project' 'dev'""");

    [Fact]
    public void Units_passSystemdsOwnCheck()
    {
        if (!File.Exists("/usr/bin/systemd-analyze")) Assert.Skip("systemd-analyze is not installed.");

        var folder = Directory.CreateTempSubdirectory("builder-units-").FullName;

        try
        {
            var service = Path.Combine(folder, ScheduleUnits.UnitName("dev") + ".service");
            var timer = Path.Combine(folder, ScheduleUnits.UnitName("dev") + ".timer");
            File.WriteAllText(service, ScheduleUnits.Service("dev", ["/usr/bin/true"]));
            File.WriteAllText(timer, ScheduleUnits.Timer("dev", new TimeOnly(3, 0)));

            var result = new ProcessRunner().Run(new ProcessStartInfo("systemd-analyze", ["--user", "verify", service, timer])
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            }, TimeSpan.FromMinutes(1), CancellationToken.None);

            result.StandardError.Should().BeEmpty();
            result.Succeeded.Should().BeTrue();
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Theory]
    [InlineData("3:00", true)]
    [InlineData("23:59", true)]
    [InlineData("24:00", false)]
    [InlineData("3pm", false)]
    public void ParseTime_acceptsTheTwentyFourHourClock(string value, bool valid) =>
        (ScheduleUnits.ParseTime(value) is not null).Should().Be(valid);
}
