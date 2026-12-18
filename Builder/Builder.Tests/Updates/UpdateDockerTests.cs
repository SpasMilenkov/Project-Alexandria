using AwesomeAssertions;
using Builder.Backups;
using Builder.Common;
using Builder.Tests.Backups;
using Builder.Updates.Services;

namespace Builder.Tests.Updates;

public sealed class UpdateDockerTests
{
    [Fact]
    public void ReadContainers_readsServicesImagesAndVolumesWithoutHelpers()
    {
        var runner = new ScriptedRunner(command => command[0] == "ps"
            ? Answer("aaa\tpostgres\tFalse\t/srv\nbbb\tpostgres\tTrue\t/srv\nccc\tpostgres\t\t\n")
            : Answer("aaa\tsha256:1\tp-postgres\ttrue\t/var/lib/postgresql=p_db;/socket=p_socket;\n"));

        var container = new UpdateDocker(runner).ReadContainers("p", CancellationToken.None).Should().ContainSingle().Which;

        container.Service.Should().Be("postgres");
        container.ImageId.Should().Be("sha256:1");
        container.ImageName.Should().Be("p-postgres");
        container.Running.Should().BeTrue();
        container.Volumes["/var/lib/postgresql"].Should().Be("p_db");
        runner.Commands[1].Should().EndWith("aaa");
    }

    [Fact]
    public void Measure_addsUpTheVolumesAndReadsTheFreeSpace()
    {
        var runner = new ScriptedRunner(_ => Answer("2048\n/dev/sda1 100 50 4096 50% /volumes/0\n"));

        new UpdateDocker(runner).Measure("image", ["a", "b"], CancellationToken.None).Should().Be((2048 * 1024, 4096 * 1024));

        runner.Commands[0].Should().Contain("a:/volumes/0:ro").And.Contain("b:/volumes/1:ro");
    }

    [Fact]
    public void RemoveVolume_alreadyGone_isFine()
    {
        var runner = new ScriptedRunner(_ => new ProcessResult(1, string.Empty, "Error response from daemon: get x: no such volume"));

        var action = () => new UpdateDocker(runner).RemoveVolume("x", CancellationToken.None);

        action.Should().NotThrow();
    }

    // Docker would create it empty, and copying that would erase the target
    [Fact]
    public void CopyVolume_missingSource_neverTouchesTheTarget()
    {
        var runner = new ScriptedRunner(_ => new ProcessResult(1, "[]", "Error response from daemon: get kept: no such volume"));

        var action = () => new UpdateDocker(runner).CopyVolume("image", "kept", "db", CancellationToken.None);

        action.Should().Throw<BackupException>().WithMessage("The volume kept was not found, so db was left as it is.*");
        runner.Commands.Should().ContainSingle().Which.Should().StartWith(["volume", "inspect"]);
    }

    // Ending the docker command leaves the container it started copying
    [Fact]
    public void CopyVolume_cancelled_removesItsContainer()
    {
        var runner = new ScriptedRunner(command => command[0] == "run" ? throw new OperationCanceledException() : Answer(string.Empty));

        var action = () => new UpdateDocker(runner).CopyVolume("image", "db", "kept", CancellationToken.None);

        action.Should().Throw<OperationCanceledException>();
        var name = runner.Commands[1][runner.Commands[1].IndexOf("--name") + 1];
        runner.Commands[^1].Should().Equal("rm", "--force", name);
    }

    // A database that does not answer yet is starting, which is not the same as changing.
    [Fact]
    public void IsMigrating_databaseSilent_isFalse()
    {
        var runner = new ScriptedRunner(command => command[0] switch
        {
            "ps" => Answer("aaa\tpostgres\t\t/srv\n"),
            "inspect" => Answer("aaa\tsha256:1\tp-postgres\ttrue\t\n"),
            _ => new ProcessResult(2, string.Empty, "connection refused"),
        });

        new UpdateDocker(runner).IsMigrating("p", CancellationToken.None).Should().BeFalse();
    }

    private static ProcessResult Answer(string output) => new(0, output, string.Empty);
}
