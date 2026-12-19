using Builder.Backups;
using Builder.Backups.PgBackRest.Models;
using Builder.Updates.Models;
using Builder.Updates.Services;

namespace Builder.Tests.Updates;

// Records every change in order and fails once at the step a test names.
internal sealed class FakeUpdateDocker(List<string> steps) : IUpdateDocker
{
    public List<StackContainer> Containers { get; } =
    [
        Container("nginx"), Container("api"), Container("pgbackrest"),
        Container("postgres", ("/var/lib/postgresql", "db")),
        Container("rabbitmq", ("/var/lib/rabbitmq", "queue")),
        Container("garage") with { ImageName = "dxflrs/garage:v2" },
    ];

    public string? FailOn { get; set; }
    public Action<string>? OnStep { get; set; }
    public long Used { get; set; } = 1000;
    public long Free { get; set; } = long.MaxValue / 2;
    public Queue<ServerState> Server { get; } = new();
    public Queue<bool> Migrating { get; } = new();

    public static ServerState Ready => new() { Status = "running", Health = "healthy", Restarts = 0 };

    public static StackContainer Container(string service, params (string Path, string Volume)[] volumes) => new()
    {
        Id = service + "-1",
        Service = service,
        ImageId = service + "-old",
        ImageName = "alexandria-established-" + service,
        Running = true,
        Volumes = volumes.ToDictionary(volume => volume.Path, volume => volume.Volume),
    };

    public IReadOnlyList<StackContainer> ReadContainers(string project, CancellationToken cancellationToken) => Containers.ToArray();

    public (long Used, long Free) Measure(string helperImage, IReadOnlyList<string> volumes, CancellationToken cancellationToken) => (Used, Free);

    public long MeasureImages(IReadOnlyList<string> imageIds, CancellationToken cancellationToken) => 100 * imageIds.Count;

    public void Stop(IReadOnlyList<string> containers, CancellationToken cancellationToken) => Record("stop " + string.Join(' ', containers), cancellationToken);

    public void RemoveContainers(IReadOnlyList<string> containers, CancellationToken cancellationToken) =>
        Record(("remove " + string.Join(' ', containers)).Trim(), cancellationToken);

    public void TagImage(string image, string name, CancellationToken cancellationToken) => Record($"tag {image} {name}", cancellationToken);

    public void RemoveImageName(string name, CancellationToken cancellationToken) => Record("untag " + name, cancellationToken);

    public void CopyVolume(string helperImage, string source, string target, CancellationToken cancellationToken) =>
        Record($"copy {source} {target}", cancellationToken);

    public void RemoveVolume(string volume, CancellationToken cancellationToken) => Record("remove volume " + volume, cancellationToken);

    public void HoldChanges(BackupStack stack, CancellationToken cancellationToken) => Record("hold changes", cancellationToken);

    public void ReloadDatabase(string container, CancellationToken cancellationToken) => Record("reload database", cancellationToken);

    public ServerState ReadServer(string project, CancellationToken cancellationToken) => Server.Count > 0 ? Server.Dequeue() : Ready;

    public bool IsMigrating(string project, CancellationToken cancellationToken) => Migrating.Count > 0 && Migrating.Dequeue();

    public void Record(string step, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        steps.Add(step);
        OnStep?.Invoke(step);
        cancellationToken.ThrowIfCancellationRequested();

        if (FailOn is null || !step.StartsWith(FailOn, StringComparison.Ordinal)) return;

        FailOn = null;

        throw new BackupException(step + " failed.");
    }
}
