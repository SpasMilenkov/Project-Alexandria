using AwesomeAssertions;
using Builder.Updates;
using Builder.Updates.Models;
using Builder.Updates.Services;

namespace Builder.Tests.Updates;

public sealed class ServerStartTests
{
    private static readonly ServerState Unhealthy = new() { Status = "running", Health = "unhealthy", Restarts = 0 };

    private readonly FakeUpdateDocker _docker = new([]);

    // Docker calls the server unhealthy long before a slow migration is done
    [Fact]
    public void Wait_unhealthyWhileMigrating_waitsAndSaysSo()
    {
        for (var i = 0; i < 3; i++)
        {
            _docker.Server.Enqueue(Unhealthy);
            _docker.Migrating.Enqueue(true);
        }

        var output = new List<string>();

        Start(TimeSpan.Zero).Wait("p", output.Add, CancellationToken.None);

        output.Should().HaveCount(3).And.AllSatisfy(line => line.Should().StartWith("Changing the database's structure for 0:00:0"));
    }

    [Fact]
    public void Wait_neitherReadyNorMigrating_givesUp()
    {
        _docker.Server.Enqueue(Unhealthy);

        var action = () => Start(TimeSpan.FromTicks(-1)).Wait("p", _ => { }, CancellationToken.None);

        action.Should().Throw<UpdateException>().WithMessage("*did not become ready*");
    }

    [Theory]
    [InlineData("exited", 0)]
    [InlineData("running", 1)]
    public void Wait_crashedWhileMigrating_failsAtOnce(string status, int restarts)
    {
        _docker.Server.Enqueue(Unhealthy);
        _docker.Migrating.Enqueue(true);
        _docker.Server.Enqueue(new ServerState { Status = status, Health = string.Empty, Restarts = restarts });

        var action = () => Start(TimeSpan.FromMinutes(5)).Wait("p", _ => { }, CancellationToken.None);

        action.Should().Throw<UpdateException>().WithMessage("*while it was changing the database's structure*");
    }

    private ServerStart Start(TimeSpan patience) => new(_docker, TimeProvider.System) { PollInterval = TimeSpan.Zero, Patience = patience };
}
