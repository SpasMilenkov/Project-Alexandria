using System.Diagnostics;
using System.Globalization;
using AwesomeAssertions;
using Builder.Backups.Models;
using Builder.Common;

namespace Builder.Tests.Integration;

// A disposable Compose stack shaped like Alexandria's database side: Postgres, the backup container
// and an app that keeps adding rows. Each stack lives in a folder of its own, with its own env file.
internal sealed class PgBackRestTestStack
{
    public const string Image = "alexandria-local-postgres:latest";

    private readonly ProcessRunner _runner;
    private readonly string? _storageNetwork;
    private readonly CancellationToken _token;

    public PgBackRestTestStack(ProcessRunner runner, string folder, string? storageNetwork, CancellationToken token)
    {
        _runner = runner;
        _storageNetwork = storageNetwork;
        _token = token;
        Folder = folder;
        Project = "builder-pgbackrest-" + Guid.NewGuid().ToString("N")[..12];
        Directory.CreateDirectory(folder);
    }

    public string Folder { get; }
    public string Project { get; }
    public string BackupFolder => Path.Combine(Folder, "backups");
    public string EnvironmentFile => Path.Combine(Folder, ".env");

    private string ComposeFile => Path.Combine(Folder, "docker-compose.yml");

    public AlexandriaDatabase Start()
    {
        WriteCompose();
        Compose("up", "--detach", "--pull", "never");
        WaitUntil(() => int.TryParse(TrySql("SELECT count(*) FROM rows"), out var rows) && rows > 2);

        return Current(new AlexandriaDatabase { ContainerId = string.Empty, ContainerName = string.Empty, Project = Project, Running = true });
    }

    // Setup and restores replace the database container.
    public AlexandriaDatabase Current(AlexandriaDatabase database)
    {
        var container = Compose("ps", "--quiet", "--no-trunc", "postgres").Trim();

        return database with { ContainerId = container, ContainerName = container };
    }

    public void Remove()
    {
        Docker(CancellationToken.None, "compose", "--project-name", Project, "--file", ComposeFile, "down", "--volumes", "--timeout", "5");
        var kept = Docker(CancellationToken.None, "volume", "ls", "--quiet", "--filter", "name=" + Project).StandardOutput
            .Split('\n', StringSplitOptions.RemoveEmptyEntries);

        if (kept.Length > 0) Docker(CancellationToken.None, ["volume", "rm", "--force", .. kept]);

        // The repository belongs to Postgres's user, so only a container can empty it.
        if (Directory.Exists(BackupFolder))
        {
            Docker(CancellationToken.None, "run", "--rm", "--network", "none", "--volume", BackupFolder + ":/backups", "--entrypoint", "find", Image,
                "/backups", "-mindepth", "1", "-delete");
        }
    }

    public string Markers() => Sql("SELECT coalesce(string_agg(name, ',' ORDER BY name), '') FROM markers");

    public void Mark(string name) => Sql($"INSERT INTO markers VALUES ('{name}') RETURNING name");

    public int Rows() => int.Parse(Sql("SELECT count(*) FROM rows"), CultureInfo.InvariantCulture);

    public void WaitForApp()
    {
        var rows = Rows();
        WaitUntil(() => Rows() > rows);
    }

    // Sends the newest changes to the backups now, instead of within the minute.
    public void Archive()
    {
        var wal = Sql("SELECT pg_walfile_name(pg_current_wal_lsn())");
        Sql("SELECT pg_switch_wal()");
        WaitUntil(() => string.CompareOrdinal(Sql("SELECT coalesce(last_archived_wal, '') FROM pg_stat_archiver"), wal) >= 0);
    }

    public IReadOnlyList<string> Volumes() =>
        Require("volume", "ls", "--quiet", "--filter", "name=" + Project).Split('\n', StringSplitOptions.RemoveEmptyEntries);

    // Everywhere a secret must not be: the containers' descriptions, the database's configuration,
    // the env file and the logs.
    public IReadOnlyList<string> Leaks(string secret)
    {
        var places = new Dictionary<string, string>
        {
            ["docker inspect"] = Require(["inspect", .. Compose("ps", "--all", "--quiet").Split('\n', StringSplitOptions.RemoveEmptyEntries)]),
            ["database configuration"] = Compose("exec", "-T", "postgres", "sh", "-c", "cat /etc/pgbackrest/*"),
            ["env file"] = File.ReadAllText(EnvironmentFile),
            ["logs"] = Compose("logs"),
        };

        return places.Where(place => place.Value.Contains(secret, StringComparison.Ordinal)).Select(place => place.Key).ToArray();
    }

    public string Sql(string query)
    {
        var answer = string.Empty;
        WaitUntil(() => (answer = TrySql(query)).Length > 0);

        return answer;
    }

    public string Compose(params string[] arguments) => Require(["compose", "--project-name", Project, "--file", ComposeFile, .. arguments]);

    public void WaitUntil(Func<bool> condition)
    {
        var waited = Stopwatch.StartNew();

        while (!condition())
        {
            waited.Elapsed.Should().BeLessThan(TimeSpan.FromMinutes(2));
            _token.WaitHandle.WaitOne(200);
        }
    }

    public string Require(params string[] arguments)
    {
        var result = Docker(_token, arguments);
        result.Succeeded.Should().BeTrue(result.StandardError);

        return result.StandardOutput;
    }

    public ProcessResult Docker(CancellationToken token, params string[] arguments) => _runner.Run(
        new ProcessStartInfo("docker", arguments) { RedirectStandardOutput = true, RedirectStandardError = true }, TimeSpan.FromMinutes(5), token);

    private string TrySql(string query) => Docker(_token, "compose", "--project-name", Project, "--file", ComposeFile,
        "exec", "-T", "postgres", "psql", "-h", "127.0.0.1", "-U", "owner", "-d", "library", "-Atc", query).StandardOutput.Trim();

    private void WriteCompose()
    {
        var init = Path.Combine(Folder, "init");
        var schema = Path.Combine(init, "schema.sql");
        Directory.CreateDirectory(init);
        File.WriteAllText(schema,
            """
            CREATE TABLE markers (name text);
            CREATE TABLE rows (id int);
            CREATE TABLE "__EFMigrationsHistory" ("MigrationId" text PRIMARY KEY, "ProductVersion" text);
            INSERT INTO "__EFMigrationsHistory" VALUES ('20261201000000_Fixture', '10.0');
            """);

        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(Folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute |
                                         UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
            File.SetUnixFileMode(init, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute |
                                       UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
            File.SetUnixFileMode(schema, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
        }

        var backupNetworks = _storageNetwork is null ? "[default]" : "[default, storage]";
        var storage = _storageNetwork is null ? string.Empty : $"  storage: {{ external: true, name: {_storageNetwork} }}";

        File.WriteAllText(ComposeFile, $$"""
        services:
          postgres:
            image: {{Image}}
            stop_grace_period: 1m
            init: true
            depends_on: { pgbackrest: { condition: service_started } }
            environment: { POSTGRES_USER: owner, POSTGRES_DB: library, POSTGRES_PASSWORD: fixture, PGBACKREST_IO_TIMEOUT: 5 }
            volumes: [data:/var/lib/postgresql, client:/etc/pgbackrest:ro, socket:/var/run/postgresql, ./init:/docker-entrypoint-initdb.d:ro]
          pgbackrest:
            image: {{Image}}
            user: postgres
            entrypoint: ["sh", "-c", "if [ -s /etc/pgbackrest/pgbackrest.conf ]; then exec pgbackrest server; fi; exec tail -f /dev/null"]
            volumes: [server:/etc/pgbackrest:ro, "${PGBACKREST_REPOSITORY:-repository}:/var/lib/pgbackrest", data:/var/lib/postgresql:ro, socket:/var/run/postgresql]
            networks: {{backupNetworks}}
          api:
            image: {{Image}}
            stop_grace_period: 1s
            environment: { PGPASSWORD: fixture }
            entrypoint: ["sh", "-c"]
            command:
              - |
                until psql -h postgres -U owner -d library -c 'SELECT 1 FROM rows LIMIT 1'; do sleep 0.3; done
                while true; do psql -q -h postgres -U owner -d library -c 'INSERT INTO rows VALUES (1)'; sleep 0.1; done
        volumes:
          data:
          client:
          server:
          socket:
          repository:
        networks:
          default: { internal: true }
        {{storage}}
        """);
    }
}
