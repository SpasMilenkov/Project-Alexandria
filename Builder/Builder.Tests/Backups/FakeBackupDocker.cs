using System.Text;
using Builder.Backups.Models;
using Builder.Backups.Services;

namespace Builder.Tests.Backups;

internal sealed class FakeBackupDocker : IBackupDocker
{
    public static readonly AlexandriaDatabase Local = new()
    {
        ContainerId = "1",
        ContainerName = "alexandria-local-postgres",
        Project = "alexandria-local",
        Running = true,
        Folder = "/srv/alexandria",
    };

    public IReadOnlyList<AlexandriaDatabase> Databases { get; set; } = [Local];
    public DatabaseFacts Facts { get; set; } = new() { SizeBytes = 1000, DockerFreeBytes = long.MaxValue };
    public DatabaseSnapshot Snapshot { get; set; } = With(("public.Files", 3), ("public.Tags", 0));
    public DatabaseSnapshot? Restored { get; set; }
    public Action? OnTestRestore { get; set; }
    public int Dumps { get; private set; }
    public int LeftoverRemovals { get; private set; }

    public static DatabaseSnapshot With(params (string Table, long Rows)[] tables) => new()
    {
        PostgresVersion = "16.11",
        LatestMigration = "20261201_Latest",
        Tables = tables.ToDictionary(table => table.Table, table => table.Rows),
    };

    public IReadOnlyList<AlexandriaDatabase> FindDatabases(CancellationToken cancellationToken) => Databases;

    public DatabaseFacts ReadFacts(AlexandriaDatabase database, CancellationToken cancellationToken) => Facts;

    public DatabaseSnapshot Dump(AlexandriaDatabase database, Stream output, CancellationToken cancellationToken)
    {
        Dumps++;
        output.Write(Encoding.ASCII.GetBytes("PGDMP-test"));

        return Snapshot;
    }

    public DatabaseSnapshot TestRestore(AlexandriaDatabase database, string dumpPath, CancellationToken cancellationToken)
    {
        OnTestRestore?.Invoke();
        cancellationToken.ThrowIfCancellationRequested();

        return Restored ?? Snapshot;
    }

    public void RemoveLeftovers(CancellationToken cancellationToken) => LeftoverRemovals++;
}
