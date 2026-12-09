using System.Globalization;
using System.Text.Json;
using Builder.Backups;
using Builder.Backups.Files;
using Builder.Backups.Models;
using Builder.Backups.Services;
using Builder.Common;
using Builder.Upgrades.Models;

namespace Builder.Upgrades.Services;

public sealed class UpgradeDocker(IProcessRunner runner) : IUpgradeDocker
{
    private const string Service = "postgres";
    private const string DataRoot = "/var/lib/postgresql";
    private const string ArchiveInContainer = "/tmp/database.tar";
    private const string PasswordHashesVariable = "ALEXANDRIA_PASSWORD_HASHES";

    // The rest of the stack may write to the database. These two never connect to it.
    private static readonly string[] KeptRunning = [Service, "garage", "rabbitmq"];

    private static readonly string InspectFormat =
        Line("index .Config.Labels \"com.docker.compose.project.config_files\"") +
        Line("index .Config.Labels \"com.docker.compose.project.working_dir\"") +
        Line("index .Config.Labels \"com.docker.compose.project.environment_file\"") +
        "{{range .Mounts}}{{if eq .Type \"volume\"}}{{.Destination}}\t{{.Name}}{{println}}{{end}}{{end}}";

    private readonly DockerCli _docker = new(runner);

    internal TimeSpan QueryTimeout { get; init; } = TimeSpan.FromMinutes(1);
    internal TimeSpan StartTimeout { get; init; } = TimeSpan.FromMinutes(2);
    internal TimeSpan BuildTimeout { get; init; } = TimeSpan.FromHours(1);
    internal TimeSpan TransferTimeout { get; init; } = TimeSpan.FromHours(2);

    public UpgradeTarget ReadTarget(AlexandriaDatabase database, CancellationToken cancellationToken)
    {
        var lines = Require(["inspect", "--format", InspectFormat, database.ContainerId], QueryTimeout,
            "Docker could not describe the database container.", cancellationToken).Split('\n').Select(line => line.Trim('\r')).ToArray();
        var files = lines[0].Split(',', StringSplitOptions.RemoveEmptyEntries);
        var current = lines.Skip(3).Select(line => line.Split('\t'))
            .FirstOrDefault(fields => fields.Length == 2 && fields[0].StartsWith(DataRoot, StringComparison.Ordinal))?[1];

        if (files.Length == 0 || current is null)
        {
            throw new BackupException("Docker does not know which Compose file or volume this database uses.");
        }

        var version = ParseVersion(Require(["exec", database.ContainerId, "sh", "-c", "echo \"PG_MAJOR=$PG_MAJOR\""], QueryTimeout,
            "The database did not report its version.", cancellationToken));
        string[] compose =
        [
            "compose", "--project-name", database.Project, "--project-directory", lines[1],
            .. files.SelectMany(file => new[] { "--file", file }),
            .. lines[2].Split(',', StringSplitOptions.RemoveEmptyEntries).SelectMany(file => new[] { "--env-file", file }),
        ];
        var described = ReadVolume(Require([.. compose, "config", "--format", "json"], QueryTimeout,
            "The Compose file could not be read.", cancellationToken));

        if (described == current)
        {
            throw new BackupException($"There is nothing to upgrade. {database.Project} runs Postgres {version}, and {files[0]} describes the same database. " +
                                      "If you expected a newer version, update Alexandria's source first.");
        }

        var existing = Require(["volume", "ls", "--quiet", "--filter", $"name=^{described}$"], QueryTimeout,
            "Docker could not list its volumes.", cancellationToken);

        if (existing.Trim().Length > 0)
        {
            throw new BackupException($"The volume for the new version, {described}, already exists and will not be overwritten. " +
                                      $"If nothing in it is needed, remove it with: docker volume rm {described}");
        }

        return new UpgradeTarget { CurrentVersion = version, CurrentVolume = current, NewVolume = described, ComposeArguments = compose };
    }

    public int BuildImage(UpgradeTarget target, CancellationToken cancellationToken)
    {
        Require([.. target.ComposeArguments, "build", Service], BuildTimeout, "The new database image could not be built.", cancellationToken);
        var image = Require([.. target.ComposeArguments, "config", "--images", Service], QueryTimeout,
            "The Compose file could not be read.", cancellationToken).Trim();

        return ParseVersion(Require(["image", "inspect", "--format", "{{range .Config.Env}}{{println .}}{{end}}", image], QueryTimeout,
            "The new database image could not be read.", cancellationToken));
    }

    public IReadOnlyList<string> FindApps(AlexandriaDatabase database, CancellationToken cancellationToken)
    {
        var apps = Require(
                [
                    "ps", "--no-trunc", "--filter", "label=com.docker.compose.project=" + database.Project,
                    "--format", "{{.ID}}\t{{.Label \"com.docker.compose.service\"}}",
                ], QueryTimeout, "Docker could not list its containers.", cancellationToken)
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.TrimEnd('\r').Split('\t'))
            .Where(fields => fields.Length == 2 && !KeptRunning.Contains(fields[1]))
            .Select(fields => fields[0])
            .ToArray();

        if (apps.Length == 0) return [];

        // Compose started them in the order they depend on each other, which a plain start does not know.
        return Require(["inspect", "--format", "{{.Name}}\t{{.State.StartedAt}}", .. apps], QueryTimeout,
                "Docker could not describe Alexandria's containers.", cancellationToken)
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.TrimEnd('\r').Split('\t'))
            .OrderBy(fields => DateTimeOffset.Parse(fields[1], CultureInfo.InvariantCulture))
            .Select(fields => fields[0].TrimStart('/'))
            .ToArray();
    }

    public IReadOnlyList<string> FindConnections(AlexandriaDatabase database, CancellationToken cancellationToken)
    {
        const string query =
            "SELECT DISTINCT coalesce(nullif(application_name, ''), 'an unnamed program') || ' at ' || coalesce(host(client_addr), 'the database container') " +
            "FROM pg_stat_activity WHERE datname = current_database() AND backend_type = 'client backend' AND pid <> pg_backend_pid()";

        return Require(
                [
                    "exec", database.ContainerId, "sh", "-c",
                    "psql --no-psqlrc --no-align --tuples-only --username=\"${POSTGRES_USER:-postgres}\" " +
                    "--dbname=\"${POSTGRES_DB:-${POSTGRES_USER:-postgres}}\" --command=\"$1\"", "sh", query,
                ], QueryTimeout, "The database did not answer.", cancellationToken)
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    public string? ReadPasswordHashes(AlexandriaDatabase database, CancellationToken cancellationToken)
    {
        const string query = "SELECT json_object_agg(rolname, rolpassword) FROM pg_authid WHERE rolcanlogin AND rolpassword IS NOT NULL";
        var hashes = Require(
            [
                "exec", database.ContainerId, "sh", "-c",
                "psql --no-psqlrc --no-align --tuples-only --username=\"${POSTGRES_USER:-postgres}\" " +
                "--dbname=\"${POSTGRES_DB:-${POSTGRES_USER:-postgres}}\" --command=\"$1\"", "sh", query,
            ], QueryTimeout, "The database did not say how its users log in.", cancellationToken).Trim();

        return hashes.Length > 0 ? hashes : null;
    }

    public void Stop(IReadOnlyList<string> containers, CancellationToken cancellationToken)
    {
        if (containers.Count == 0) return;

        Require(["stop", "--time", "60", .. containers], StartTimeout, "Alexandria could not be stopped.", cancellationToken);
    }

    public void Start(IReadOnlyList<string> containers, CancellationToken cancellationToken)
    {
        var problems = new List<string>();

        // All are tried, so one that fails does not keep the rest stopped.
        foreach (var container in containers)
        {
            try
            {
                Require(["start", container], StartTimeout, $"{container} could not be started.", cancellationToken);
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                problems.Add(error.Message);
            }
        }

        if (problems.Count > 0) throw new BackupException(string.Join(" ", problems));
    }

    public void StartDatabase(AlexandriaDatabase database, CancellationToken cancellationToken)
    {
        Require(["start", database.ContainerId], StartTimeout, "The database could not be started.", cancellationToken);
        _docker.WaitForDatabase(database.ContainerId, "The database", StartTimeout, cancellationToken);
    }

    // A one-off container of the same service, so it gets the settings, users and volume of the real
    // one while the old container still exists to go back to.
    public DatabaseSnapshot Restore(UpgradeTarget target, string archivePath, string? passwordHashes, CancellationToken cancellationToken)
    {
        const string load =
            "tar xOf " + ArchiveInContainer + " " + BackupFiles.DumpEntry + " | pg_restore --exit-on-error --no-owner --no-privileges " +
            "--username=\"$POSTGRES_USER\" --dbname=\"$POSTGRES_DB\" && " +
            "vacuumdb --quiet --analyze-only --username=\"$POSTGRES_USER\" --dbname=\"$POSTGRES_DB\"";
        var container = "alexandria-upgrade-" + Guid.NewGuid().ToString("N");

        try
        {
            // Not cancellable, because Docker could still create the container after it was removed below.
            Require([.. target.ComposeArguments, "run", "--detach", "--no-deps", "--pull", "never", "--name", container, Service], StartTimeout,
                "The new database could not be created.", CancellationToken.None);
            _docker.WaitForDatabase(container, "The new database", StartTimeout, cancellationToken);
            Require(["cp", "--quiet", archivePath, $"{container}:{ArchiveInContainer}"], TransferTimeout,
                "The backup could not be copied into the new database.", cancellationToken);
            Require(["exec", container, "sh", "-c", load], TransferTimeout, "The backup could not be loaded into the new version.", cancellationToken);

            if (passwordHashes is not null) SetPasswordHashes(container, passwordHashes, cancellationToken);

            var report = DockerCli.Require(_docker.Run(["exec", container, .. SnapshotScript.Command(SnapshotScript.Report)], TransferTimeout, cancellationToken),
                "The new database could not be read.");

            // A clean shutdown, because the real container continues with these files.
            Require(["stop", "--time", "60", container], StartTimeout, "The new database could not be stopped.", cancellationToken);

            return SnapshotScript.Parse(report.StandardError);
        }
        finally
        {
            _docker.Run(["rm", "--force", "--volumes", container], QueryTimeout, CancellationToken.None);
        }
    }

    public void RemoveNewVolume(UpgradeTarget target, CancellationToken cancellationToken) =>
        Require(["volume", "rm", "--force", target.NewVolume], QueryTimeout, "The unfinished new volume could not be removed.", cancellationToken);

    public void Switch(UpgradeTarget target, CancellationToken cancellationToken)
    {
        Require([.. target.ComposeArguments, "up", "--detach", "--no-deps", "--no-build", "--pull", "never", Service], StartTimeout,
            "The new database container could not be started.", cancellationToken);
        var container = Require([.. target.ComposeArguments, "ps", "--quiet", Service], QueryTimeout,
            "The new database container could not be found.", cancellationToken).Trim();

        _docker.WaitForDatabase(container, "The new database", StartTimeout, cancellationToken);
    }

    // The new database sets up its roles with the passwords its Compose file has now, which can differ
    // from the ones the old database was created with and the apps still use. Roles the new database
    // does not have are skipped, since the restore gave them no rights. The hashes reach psql through
    // the environment, because Docker records the arguments of every exec.
    private void SetPasswordHashes(string container, string passwordHashes, CancellationToken cancellationToken)
    {
        const string script =
            "\\getenv hashes " + PasswordHashesVariable + "\n" +
            "SELECT format('ALTER ROLE %I PASSWORD %L', role.rolname, hash.value) " +
            "FROM json_each_text(:'hashes'::json) AS hash JOIN pg_roles AS role ON role.rolname = hash.key \\gexec\n";
        var result = _docker.Run(["exec", "--env", PasswordHashesVariable, container, .. SnapshotScript.Command(script)], QueryTimeout, cancellationToken,
            new Dictionary<string, string> { [PasswordHashesVariable] = passwordHashes });

        if (result.TimedOut) throw new BackupException("The passwords could not be given to the new database. Docker took too long to answer.");

        // Without the detail, because psql quotes a failed statement and with it a hash.
        if (!result.Succeeded) throw new BackupException("The new database did not accept the passwords of the old one.");
    }

    // The full description contains passwords, so only the one volume name leaves this method.
    private static string ReadVolume(string composeConfig)
    {
        using var document = JsonDocument.Parse(composeConfig);
        var root = document.RootElement;

        if (root.GetProperty("services").TryGetProperty(Service, out var service) && service.TryGetProperty("volumes", out var mounts))
        {
            foreach (var mount in mounts.EnumerateArray().Where(mount => mount.GetProperty("type").GetString() == "volume" &&
                         mount.GetProperty("target").GetString()!.StartsWith(DataRoot, StringComparison.Ordinal)))
            {
                return root.GetProperty("volumes").GetProperty(mount.GetProperty("source").GetString()!).GetProperty("name").GetString()!;
            }
        }

        throw new BackupException("The Compose file does not describe a database volume.");
    }

    private static int ParseVersion(string environment)
    {
        const string name = "PG_MAJOR=";
        var line = environment.Split('\n', StringSplitOptions.TrimEntries).FirstOrDefault(line => line.StartsWith(name, StringComparison.Ordinal));

        return int.TryParse(line?[name.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out var version)
            ? version
            : throw new BackupException("The Postgres version could not be read.");
    }

    private string Require(IReadOnlyList<string> arguments, TimeSpan timeout, string problem, CancellationToken cancellationToken) =>
        DockerCli.Require(_docker.Run(arguments, timeout, cancellationToken), problem).StandardOutput;

    private static string Line(string expression) => "{{println (" + expression + ")}}";
}
