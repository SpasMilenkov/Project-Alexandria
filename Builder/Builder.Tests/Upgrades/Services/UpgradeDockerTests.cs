using AwesomeAssertions;
using Builder.Backups;
using Builder.Common;
using Builder.Tests.Backups;
using Builder.Upgrades.Services;

namespace Builder.Tests.Upgrades.Services;

public sealed class UpgradeDockerTests
{
    [Fact]
    public void Start_someFail_startsTheRestAndNamesEachFailure()
    {
        var runner = new ScriptedRunner(arguments => arguments[1] switch
        {
            "api" => new ProcessResult(1, string.Empty, "port is already allocated"),
            "worker" => throw new TimeoutException("worker did not answer"),
            _ => new ProcessResult(0, string.Empty, string.Empty),
        });

        var start = () => new UpgradeDocker(runner).Start(["api", "worker", "nginx"], TestContext.Current.CancellationToken);

        start.Should().Throw<BackupException>().WithMessage("api could not be started. port is already allocated worker did not answer");
        runner.Commands.Select(arguments => arguments[1]).Should().Equal("api", "worker", "nginx");
    }
}
