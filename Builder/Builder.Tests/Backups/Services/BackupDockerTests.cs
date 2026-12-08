using System.Diagnostics;
using AwesomeAssertions;
using Builder.Backups;
using Builder.Backups.Services;
using Builder.Common;

namespace Builder.Tests.Backups.Services;

public class BackupDockerTests
{
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;

    [Fact]
    public void FindDatabases_listsOnlyAlexandriaStacks_andMarksStoppedOnes()
    {
        var runner = new ScriptedRunner(_ => new ProcessResult(0, string.Join('\n',
            Row("a", "running", "alexandria-local", "postgres"),
            Row("b", "running", "alexandria-local", "garage"),
            Row("c", "exited", "alexandria-dev", "postgres"),
            Row("d", "exited", "alexandria-dev", "garage"),
            Row("e", "running", "some-blog", "postgres"),
            Row("f", "running", "alexandria-local", "postgres", oneOff: "True")), string.Empty));

        var databases = new BackupDocker(runner).FindDatabases(_token);

        databases.Select(database => (database.Project, database.ContainerId, database.Running))
            .Should().Equal(("alexandria-dev", "c", false), ("alexandria-local", "a", true));
    }

    [Fact]
    public void TestRestore_failedRestore_stillRemovesItsContainerAndVolume()
    {
        var runner = new ScriptedRunner(arguments => arguments.Contains("pg_restore")
            ? new ProcessResult(1, string.Empty, "pg_restore: error: input file appears to be damaged")
            : new ProcessResult(0, "sha256:image", string.Empty));

        var restore = () => new BackupDocker(runner).TestRestore(FakeBackupDocker.Local, "/tmp/dump", _token);

        restore.Should().Throw<BackupException>().WithMessage("*appears to be damaged*");
        var started = runner.Commands.Single(arguments => arguments[0] == "run");
        var name = started[started.IndexOf("--name") + 1];
        runner.Commands[^1].Should().Equal("rm", "--force", "--volumes", name);
        started.Should().ContainInConsecutiveOrder("--network", "none");
    }

    private static string Row(string id, string state, string project, string service, string oneOff = "False") =>
        string.Join('\t', id, $"{project}-{service}", state, project, service, oneOff, "/srv/" + project);

    private sealed class ScriptedRunner(Func<List<string>, ProcessResult> answer) : IProcessRunner
    {
        public List<List<string>> Commands { get; } = [];

        public ProcessResult Run(ProcessStartInfo startInfo, TimeSpan timeout, CancellationToken cancellationToken,
            Action<string>? onStandardOutput = null, Action<string>? onStandardError = null, bool captureOutput = true)
        {
            Commands.Add([.. startInfo.ArgumentList]);

            return answer(Commands[^1]);
        }
    }
}
