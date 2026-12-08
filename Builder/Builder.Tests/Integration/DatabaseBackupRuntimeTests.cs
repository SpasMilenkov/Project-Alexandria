using System.Diagnostics;
using AwesomeAssertions;
using Builder.Backups;
using Builder.Backups.Files;
using Builder.Backups.Models;
using Builder.Backups.Services;
using Builder.Common;

namespace Builder.Tests.Integration;

// Backs up a disposable Postgres container. It carries no Compose labels, so it is never mistaken
// for an installation.
[Trait("Category", "Docker")]
public sealed class DatabaseBackupRuntimeTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("builder-backup-runtime-").FullName;
    private readonly string _container = "builder-backup-test-" + Guid.NewGuid().ToString("N");
    private readonly ProcessRunner _runner = new();
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;

    private AlexandriaDatabase Database => new() { ContainerId = _container, ContainerName = _container, Project = "backup-test", Running = true };

    public void Dispose()
    {
        if (Environment.GetEnvironmentVariable("ALEXANDRIA_BUILDER_DOCKER_TESTS") == "1")
        {
            Docker(CancellationToken.None, "rm", "--force", "--volumes", _container);
        }

        Directory.Delete(_root, recursive: true);
    }

    [DockerFact]
    public async Task Run_whileRowsAreBeingAdded_backsUpOneConsistentMoment()
    {
        Start();
        Sql("""CREATE TABLE "Odd ""Name" (id int); INSERT INTO "Odd ""Name" SELECT generate_series(1, 200000)""");
        Sql("""CREATE TABLE "__EFMigrationsHistory" ("MigrationId" text); INSERT INTO "__EFMigrationsHistory" VALUES ('1_First'), ('2_Second')""");
        using var stop = new CancellationTokenSource();
        var writer = Task.Run(() =>
        {
            while (!stop.IsCancellationRequested) Sql("""INSERT INTO "Odd ""Name" VALUES (0)""");
        }, _token);
        BackupResult result;

        try
        {
            result = Backup().Run(Database, "Busy", Path.Combine(_root, "backups"), null, _token);
        }
        finally
        {
            await stop.CancelAsync();
            await writer;
        }

        result.Tables.Should().Be(2);
        result.Rows.Should().BeGreaterThanOrEqualTo(200002);
        CheckContainers().Should().BeEmpty();
        var check = new ProcessStartInfo("sha256sum", ["-c", "SHA256SUMS"])
        {
            WorkingDirectory = result.Folder,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        _runner.Run(check, TimeSpan.FromSeconds(30), _token).Succeeded.Should().BeTrue();
    }

    [DockerFact]
    public void TestRestore_damagedDump_isRefusedAndCleanedUp()
    {
        Start();
        Sql("CREATE TABLE files (id int); INSERT INTO files SELECT generate_series(1, 50000)");
        var docker = new BackupDocker(_runner);
        var path = Path.Combine(_root, "damaged.dump");

        using (var dump = File.Create(path))
        {
            docker.Dump(Database, dump, _token);
            dump.SetLength(dump.Length / 2);
        }

        var restore = () => docker.TestRestore(Database, path, _token);

        restore.Should().Throw<BackupException>();
        CheckContainers().Should().BeEmpty();
    }

    private DatabaseBackup Backup() => new(new BackupDocker(_runner),
        new BackupFolders { Default = Path.Combine(_root, "backups"), Work = Path.Combine(_root, "work") }, TimeProvider.System);

    private void Start()
    {
        Require("run", "--detach", "--pull", "never", "--network", "none", "--name", _container,
            "--env", "POSTGRES_USER=owner", "--env", "POSTGRES_DB=library", "--env", "POSTGRES_HOST_AUTH_METHOD=trust", "alexandria-local-postgres:latest");
        var waited = Stopwatch.StartNew();

        while (!Docker(_token, "exec", _container, "pg_isready", "--quiet", "--host=127.0.0.1").Succeeded)
        {
            waited.Elapsed.Should().BeLessThan(TimeSpan.FromMinutes(1));
            _token.WaitHandle.WaitOne(250);
        }
    }

    private void Sql(string command) => Require("exec", _container, "psql", "--quiet", "--username=owner", "--dbname=library", "--command=" + command);

    private string CheckContainers() =>
        Require("ps", "--all", "--quiet", "--filter", "label=" + BackupDocker.CheckLabel).StandardOutput.Trim();

    private ProcessResult Require(params string[] arguments)
    {
        var result = Docker(_token, arguments);
        result.Succeeded.Should().BeTrue(result.StandardError);

        return result;
    }

    private ProcessResult Docker(CancellationToken token, params string[] arguments) => _runner.Run(
        new ProcessStartInfo("docker", arguments) { RedirectStandardOutput = true, RedirectStandardError = true }, TimeSpan.FromMinutes(1), token);
}
