using Builder.Backups;
using Builder.Backups.Models;
using Builder.Tests.Backups;
using Builder.Upgrades.Models;
using Builder.Upgrades.Services;

namespace Builder.Tests.Upgrades;

// Records what was done to the stack, in order.
internal sealed class FakeUpgradeDocker(FakeBackupDocker backup) : IUpgradeDocker
{
    public const string NewDatabase = "db-2";

    public List<string> Steps { get; } = [];
    public int ImageVersion { get; set; } = 18;
    public IReadOnlyList<string> Connections { get; set; } = [];
    public DatabaseSnapshot? Restored { get; set; }
    public string? PasswordHashes { get; set; } = """{"owner": "SCRAM-SHA-256$old"}""";
    public string? RestoredPasswordHashes { get; private set; }
    public Action<string>? OnStep { get; set; }
    public string? FailOn { get; set; }
    public Exception? Failure { get; set; }

    public UpgradeTarget ReadTarget(AlexandriaDatabase database, CancellationToken cancellationToken) => new()
    {
        CurrentVersion = 16,
        CurrentVolume = "old-volume",
        NewVolume = "new-volume",
        ComposeArguments = ["compose"],
    };

    public int BuildImage(UpgradeTarget target, CancellationToken cancellationToken) => ImageVersion;

    public IReadOnlyList<string> FindApps(AlexandriaDatabase database, CancellationToken cancellationToken) => ["api", "nginx"];

    public IReadOnlyList<string> FindConnections(AlexandriaDatabase database, CancellationToken cancellationToken) => Connections;

    public string? ReadPasswordHashes(AlexandriaDatabase database, CancellationToken cancellationToken)
    {
        Record("read passwords", cancellationToken);

        return PasswordHashes;
    }

    public void Stop(IReadOnlyList<string> containers, CancellationToken cancellationToken) => Record("stop " + string.Join(' ', containers), cancellationToken);

    public void Start(IReadOnlyList<string> containers, CancellationToken cancellationToken) => Record("start " + string.Join(' ', containers), cancellationToken);

    public void StartDatabase(AlexandriaDatabase database, CancellationToken cancellationToken) => Record("start old database", cancellationToken);

    public DatabaseSnapshot Restore(UpgradeTarget target, string archivePath, string? passwordHashes, CancellationToken cancellationToken)
    {
        RestoredPasswordHashes = passwordHashes;
        Record(File.Exists(archivePath) ? "restore" : "restore without a backup", cancellationToken);

        return Restored ?? backup.Snapshot;
    }

    public void RemoveNewVolume(UpgradeTarget target, CancellationToken cancellationToken) => Record("remove " + target.NewVolume, cancellationToken);

    public string Switch(UpgradeTarget target, CancellationToken cancellationToken)
    {
        Record("switch", cancellationToken);

        return NewDatabase;
    }

    private void Record(string step, CancellationToken cancellationToken)
    {
        Steps.Add(step);
        OnStep?.Invoke(step);
        cancellationToken.ThrowIfCancellationRequested();

        if (step == FailOn) throw Failure ?? new BackupException(step + " failed.");
    }
}
