using AwesomeAssertions;
using Builder.Backups;
using Builder.Common;
using Builder.Tests.Backups;
using Builder.Upgrades.Models;
using Builder.Upgrades.Services;

namespace Builder.Tests.Upgrades.Services;

public sealed class UpgradeDockerTests
{
    private const string Hash = "SCRAM-SHA-256$4096:c2FsdA==$secret";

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

    [Fact]
    public void Restore_settingPasswordsTimesOut_saysDockerWasSlow()
    {
        var runner = AnswerPasswords(new ProcessResult(-1, string.Empty, string.Empty, TimedOut: true));

        var restore = () => Restore(runner);

        restore.Should().Throw<BackupException>().WithMessage("*Docker took too long to answer.");
    }

    // psql quotes the statement it failed on
    [Fact]
    public void Restore_passwordsRefused_neverShowsAHash()
    {
        var runner = AnswerPasswords(new ProcessResult(1, string.Empty, $"ERROR: invalid password LINE 1: ALTER ROLE owner PASSWORD '{Hash}'"));

        var restore = () => Restore(runner);

        restore.Should().Throw<BackupException>().WithMessage("The new database did not accept the passwords of the old one.");
        runner.Commands.SelectMany(arguments => arguments).Should().NotContain(argument => argument.Contains(Hash));
        runner.Commands[^1].Take(2).Should().Equal("rm", "--force");
    }

    private static ScriptedRunner AnswerPasswords(ProcessResult answer) => new(arguments =>
        arguments.Contains("--env") ? answer : new ProcessResult(0, string.Empty, string.Empty));

    private static void Restore(ScriptedRunner runner)
    {
        var target = new UpgradeTarget { CurrentVersion = 16, CurrentVolume = "old", NewVolume = "new", ComposeArguments = ["compose"] };

        new UpgradeDocker(runner).Restore(target, "/backups/database.tar", $$"""{"owner": "{{Hash}}"}""", TestContext.Current.CancellationToken);
    }
}
