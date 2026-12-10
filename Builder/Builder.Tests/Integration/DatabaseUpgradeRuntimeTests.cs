using System.Diagnostics;
using AwesomeAssertions;
using Builder.Backups.Files;
using Builder.Backups.Models;
using Builder.Backups.PgBackRest.Services;
using Builder.Backups.Services;
using Builder.Common;
using Builder.Upgrades;
using Builder.Upgrades.Models;
using Builder.Upgrades.Services;

namespace Builder.Tests.Integration;

// Upgrades a disposable Compose stack from Postgres 16, with an app that keeps adding rows.
[Trait("Category", "Docker")]
public sealed class DatabaseUpgradeRuntimeTests : IDisposable
{
    private const string OldDatabase = "image: postgres:16-alpine\n    volumes: [old_data:/var/lib/postgresql/data, ./init:/docker-entrypoint-initdb.d:ro]";
    private const string NewDatabase = "image: alexandria-local-postgres:latest\n    volumes: [new_data:/var/lib/postgresql, ./init:/docker-entrypoint-initdb.d:ro]";

    private readonly string _root = Directory.CreateTempSubdirectory("builder-upgrade-runtime-").FullName;
    private readonly string _project = "builder-upgrade-" + Guid.NewGuid().ToString("N");
    private readonly ProcessRunner _runner = new();
    private readonly CancellationToken _token = TestContext.Current.CancellationToken;

    private string ComposeFile => Path.Combine(_root, "docker-compose.yml");

    public void Dispose()
    {
        if (Environment.GetEnvironmentVariable("ALEXANDRIA_BUILDER_DOCKER_TESTS") == "1")
        {
            Docker(CancellationToken.None, "compose", "--project-name", _project, "--file", ComposeFile, "down", "--volumes", "--timeout", "5");
            Docker(CancellationToken.None, "volume", "rm", "--force", _project + "_old_data", _project + "_new_data");
        }

        Directory.Delete(_root, recursive: true);
    }

    [DockerFact]
    public void Run_updatedComposeFile_movesEveryRowAndTheAppContinues()
    {
        var database = StartOnPostgres16();
        WriteCompose(NewDatabase);

        var result = Upgrade(database, _token);

        (result.FromVersion, result.ToVersion, result.OldVolume).Should().Be((16, 18, _project + "_old_data"));
        Sql("SELECT current_setting('server_version_num')::int / 10000").Should().Be("18");
        var moved = Rows();
        moved.Should().BeGreaterThanOrEqualTo((int)result.Rows);
        WaitUntil(() => Rows() > moved);
        Require("volume", "ls", "--quiet", "--filter", "name=" + _project).Should().Contain("_old_data").And.Contain("_new_data");
        Require("ps", "--all", "--quiet", "--filter", "name=alexandria-upgrade-").Should().BeEmpty();
    }

    // The new database is created with the Compose file's current passwords, while the apps keep the
    // ones the old database was created with. The second role comes from an init script, like the
    // metrics exporter's.
    [DockerFact]
    public void Run_composePasswordsChangedSinceTheOldDatabase_everyRoleKeepsItsLogin()
    {
        var database = StartOnPostgres16();
        WriteCompose(NewDatabase, password: "changed");

        Upgrade(database, _token);

        var moved = Rows();
        WaitUntil(() => Rows() > moved);
        Compose("exec", "-T", "--env", "PGPASSWORD=fixture", "api", "psql", "-h", "postgres", "-U", "reader", "-d", "library", "-Atc", "SELECT 1")
            .Trim().Should().Be("1");
    }

    [DockerFact]
    public void Run_cancelledWhileLoading_leavesPostgres16Running()
    {
        var database = StartOnPostgres16();
        WriteCompose(NewDatabase);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(_token);

        var upgrade = () => Upgrade(database, cancellation.Token, stage =>
        {
            if (stage == UpgradeStage.Restoring) cancellation.CancelAfter(TimeSpan.FromSeconds(2));
        });

        upgrade.Should().Throw<OperationCanceledException>();
        Sql("SELECT current_setting('server_version_num')::int / 10000").Should().Be("16");
        var kept = Rows();
        WaitUntil(() => Rows() > kept);
        Require("volume", "ls", "--quiet", "--filter", "name=" + _project).Should().NotContain("_new_data");
        Require("ps", "--all", "--quiet", "--filter", "name=alexandria-upgrade-").Should().BeEmpty();
    }

    [DockerFact]
    public void Run_sourceNotUpdated_saysSoAndChangesNothing()
    {
        var database = StartOnPostgres16();

        var upgrade = () => Upgrade(database, _token);

        upgrade.Should().Throw<Exception>().Where(error => UpgradeException.Explains(error)).WithMessage("There is nothing to upgrade*");
        Require("ps", "--quiet", "--no-trunc", "--filter", "id=" + database.ContainerId).Trim().Should().Be(database.ContainerId);
    }

    private UpgradeResult Upgrade(AlexandriaDatabase database, CancellationToken cancellationToken, Action<UpgradeStage>? onStage = null)
    {
        var folders = new BackupFolders { Default = Path.Combine(_root, "backups"), Work = Path.Combine(_root, "work") };
        var backup = new DatabaseBackup(new BackupDocker(_runner), folders, TimeProvider.System);

        return new DatabaseUpgrade(new UpgradeDocker(_runner), new PgBackRestDocker(_runner), backup, folders).Run(database, onStage, cancellationToken);
    }

    private AlexandriaDatabase StartOnPostgres16()
    {
        WriteCompose(OldDatabase);
        Compose("up", "--detach", "--pull", "never");
        var container = Compose("ps", "--quiet", "--no-trunc", "postgres").Trim();
        WaitUntil(() => int.TryParse(TrySql("SELECT count(*) FROM rows"), out var rows) && rows > 2);

        return new AlexandriaDatabase { ContainerId = container, ContainerName = container, Project = _project, Running = true };
    }

    private void WriteCompose(string database, string password = "fixture")
    {
        WriteInitScript();
        File.WriteAllText(ComposeFile, $$"""
        services:
          postgres:
            {{database}}
            environment: { POSTGRES_USER: owner, POSTGRES_DB: library, POSTGRES_PASSWORD: {{password}}, READER_PASSWORD: {{password}} }
          api:
            image: postgres:16-alpine
            stop_grace_period: 1s
            environment: { PGPASSWORD: fixture }
            entrypoint: ["sh", "-c"]
            command:
              - |
                until psql -h postgres -U owner -d library -c 'CREATE TABLE IF NOT EXISTS rows (id int)'; do sleep 0.3; done
                while true; do psql -q -h postgres -U owner -d library -c 'INSERT INTO rows VALUES (1)'; sleep 0.1; done
        volumes:
          {{(database == OldDatabase ? "old_data" : "new_data")}}:
        networks:
          default: { internal: true }
        """);
    }

    // Readable by Postgres's user in the container, which the private temporary folder is not.
    private void WriteInitScript()
    {
        var folder = Path.Combine(_root, "init");
        var script = Path.Combine(folder, "reader.sh");
        Directory.CreateDirectory(folder);
        File.WriteAllText(script, "psql -v ON_ERROR_STOP=1 -U \"$POSTGRES_USER\" -d \"$POSTGRES_DB\" -c \"CREATE ROLE reader LOGIN PASSWORD '$READER_PASSWORD'\"\n");

        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute |
                                         UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
            File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
        }
    }

    private int Rows() => int.Parse(Sql("SELECT count(*) FROM rows"));

    private string Sql(string query)
    {
        var answer = string.Empty;
        WaitUntil(() => (answer = TrySql(query)).Length > 0);

        return answer;
    }

    private string TrySql(string query) => Docker(_token, "compose", "--project-name", _project, "--file", ComposeFile,
        "exec", "-T", "postgres", "psql", "-h", "127.0.0.1", "-U", "owner", "-d", "library", "-Atc", query).StandardOutput.Trim();

    private void WaitUntil(Func<bool> condition)
    {
        var waited = Stopwatch.StartNew();

        while (!condition())
        {
            waited.Elapsed.Should().BeLessThan(TimeSpan.FromMinutes(1));
            _token.WaitHandle.WaitOne(200);
        }
    }

    private string Compose(params string[] arguments) => Require(["compose", "--project-name", _project, "--file", ComposeFile, .. arguments]);

    private string Require(params string[] arguments)
    {
        var result = Docker(_token, arguments);
        result.Succeeded.Should().BeTrue(result.StandardError);

        return result.StandardOutput;
    }

    private ProcessResult Docker(CancellationToken token, params string[] arguments) => _runner.Run(
        new ProcessStartInfo("docker", arguments) { RedirectStandardOutput = true, RedirectStandardError = true }, TimeSpan.FromMinutes(2), token);
}
