using System.Diagnostics;
using System.Globalization;
using Builder.Backups.Models;
using Builder.Common;

namespace Builder.Backups.Services;

public sealed class BackupDocker(IProcessRunner runner) : IBackupDocker
{
    internal const string CheckLabel = "dev.alexandria.backup-check";

    private const string CheckName = "alexandria_check";
    private const string DumpInContainer = "/tmp/database.dump";

    // Every Alexandria stack runs both, which tells it apart from other projects with a Postgres.
    private const string DatabaseService = "postgres";
    private const string StorageService = "garage";

    private static readonly string ListFormat = string.Join('\t',
        "{{.ID}}", "{{.Names}}", "{{.State}}",
        "{{.Label \"com.docker.compose.project\"}}",
        "{{.Label \"com.docker.compose.service\"}}",
        "{{.Label \"com.docker.compose.oneoff\"}}",
        "{{.Label \"com.docker.compose.project.working_dir\"}}");

    internal TimeSpan QueryTimeout { get; init; } = TimeSpan.FromSeconds(30);
    internal TimeSpan StartTimeout { get; init; } = TimeSpan.FromMinutes(2);

    // Only there to end a hang, so a scheduled backup cannot block the next one for good.
    internal TimeSpan TransferTimeout { get; init; } = TimeSpan.FromHours(2);

    public IReadOnlyList<AlexandriaDatabase> FindDatabases(CancellationToken cancellationToken)
    {
        var result = Require(Run(["ps", "--all", "--no-trunc", "--filter", "label=com.docker.compose.project", "--format", ListFormat],
            QueryTimeout, cancellationToken), "Docker could not list its containers.");
        var containers = result.StandardOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.TrimEnd('\r').Split('\t'))
            .Where(fields => fields.Length == 7 && !fields[5].Equals("true", StringComparison.OrdinalIgnoreCase))
            .ToArray();
        var alexandria = containers.Where(fields => fields[4] == StorageService).Select(fields => fields[3]).ToHashSet(StringComparer.Ordinal);

        return containers.Where(fields => fields[4] == DatabaseService && alexandria.Contains(fields[3]))
            .Select(fields => new AlexandriaDatabase
            {
                ContainerId = fields[0],
                ContainerName = fields[1],
                Running = fields[2] == "running",
                Project = fields[3],
                Folder = fields[6],
            })
            .OrderBy(database => database.Project, StringComparer.Ordinal)
            .ToArray();
    }

    public DatabaseFacts ReadFacts(AlexandriaDatabase database, CancellationToken cancellationToken)
    {
        const string script =
            "psql --no-psqlrc --no-align --tuples-only --username=\"${POSTGRES_USER:-postgres}\" " +
            "--dbname=\"${POSTGRES_DB:-${POSTGRES_USER:-postgres}}\" --command='SELECT pg_database_size(current_database())' " +
            "&& df -Pk \"$PGDATA\" | tail -n 1";
        var facts = Require(Run(["exec", database.ContainerId, "sh", "-c", script], QueryTimeout, cancellationToken),
            "The database did not answer.");
        var lines = facts.StandardOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var disk = lines.Length == 2 ? lines[1].Split(' ', StringSplitOptions.RemoveEmptyEntries) : [];

        if (disk.Length < 4 ||
            !long.TryParse(lines[0], NumberStyles.None, CultureInfo.InvariantCulture, out var size) ||
            !long.TryParse(disk[3], NumberStyles.None, CultureInfo.InvariantCulture, out var freeKb))
        {
            throw new BackupException("The database's size and free space could not be read.");
        }

        var mounts = Require(Run(["inspect", "--format", "{{range .Mounts}}{{.Destination}}\t{{.Source}}{{println}}{{end}}", database.ContainerId],
            QueryTimeout, cancellationToken), "Docker could not describe the database container.");
        var data = mounts.StandardOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.TrimEnd('\r').Split('\t'))
            .FirstOrDefault(fields => fields.Length == 2 && fields[0].StartsWith("/var/lib/postgresql", StringComparison.Ordinal));

        return new DatabaseFacts { SizeBytes = size, DockerFreeBytes = freeKb * 1024, DataPath = data?[1] };
    }

    public DatabaseSnapshot Dump(AlexandriaDatabase database, Stream output, CancellationToken cancellationToken)
    {
        var info = Command(["exec", database.ContainerId, .. SnapshotScript.Command(SnapshotScript.DumpAndReport)]);
        var result = runner.RunToStream(info, output, TransferTimeout, cancellationToken);

        return SnapshotScript.Parse(Require(result, "The database could not be dumped.").StandardError);
    }

    public DatabaseSnapshot TestRestore(AlexandriaDatabase database, string dumpPath, CancellationToken cancellationToken)
    {
        var image = Require(Run(["inspect", "--format", "{{.Image}}", database.ContainerId], QueryTimeout, cancellationToken),
            "Docker could not describe the database container.").StandardOutput.Trim();

        // Named up front, so it can be removed even when starting it is interrupted.
        var container = "alexandria-backup-check-" + Guid.NewGuid().ToString("N");

        try
        {
            Require(Run(StartArguments(container, image), StartTimeout, cancellationToken), "The temporary test database could not be started.");
            WaitUntilReady(container, cancellationToken);
            Require(Run(["cp", "--quiet", dumpPath, $"{container}:{DumpInContainer}"], TransferTimeout, cancellationToken),
                "The dump could not be copied into the temporary test database.");
            Require(Run(
                [
                    "exec", container, "pg_restore", "--exit-on-error", "--no-owner", "--no-privileges",
                    "--username=" + CheckName, "--dbname=" + CheckName, DumpInContainer,
                ], TransferTimeout, cancellationToken), "The dump could not be restored, so it was not kept.");
            var report = Run(["exec", container, .. SnapshotScript.Command(SnapshotScript.Report)], TransferTimeout, cancellationToken);

            return SnapshotScript.Parse(Require(report, "The restored copy could not be read.").StandardError);
        }
        finally
        {
            // A container that survives this is found by its label and removed before the next backup.
            Run(["rm", "--force", "--volumes", container], QueryTimeout, CancellationToken.None);
        }
    }

    public void RemoveLeftovers(CancellationToken cancellationToken)
    {
        var found = Require(Run(["ps", "--all", "--quiet", "--filter", $"label={CheckLabel}={Environment.UserName}"], QueryTimeout, cancellationToken),
            "Docker could not list its containers.");
        var containers = found.StandardOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        if (containers.Length == 0) return;

        Require(Run(["rm", "--force", "--volumes", .. containers], QueryTimeout, cancellationToken),
            "A test database left by an interrupted backup could not be removed.");
    }

    // The container is thrown away, so it trades crash safety for speed. Parallel workers are off
    // because they need more shared memory than Docker gives a container by default.
    private static string[] StartArguments(string container, string image) =>
    [
        "run", "--detach", "--rm", "--pull", "never", "--network", "none", "--memory", "512m",
        "--name", container, "--label", $"{CheckLabel}={Environment.UserName}",
        "--env", "POSTGRES_USER=" + CheckName, "--env", "POSTGRES_DB=" + CheckName,
        "--env", "POSTGRES_HOST_AUTH_METHOD=trust",
        "--env", "POSTGRES_INITDB_ARGS=--encoding=UTF8 --locale=en_US.UTF-8",
        image,
        "-c", "fsync=off", "-c", "full_page_writes=off", "-c", "max_wal_size=256MB",
        "-c", "max_parallel_maintenance_workers=0", "-c", "max_parallel_workers_per_gather=0",
    ];

    // Asked over TCP because the image first runs a setup server that only listens on its socket.
    private void WaitUntilReady(string container, CancellationToken cancellationToken)
    {
        var waited = Stopwatch.StartNew();

        while (!Run(["exec", container, "pg_isready", "--quiet", "--host=127.0.0.1", "--username=" + CheckName],
                   QueryTimeout, cancellationToken).Succeeded)
        {
            if (waited.Elapsed > StartTimeout)
            {
                throw new BackupException("The temporary test database did not become ready.");
            }

            cancellationToken.WaitHandle.WaitOne(TimeSpan.FromMilliseconds(250));
            cancellationToken.ThrowIfCancellationRequested();
        }
    }

    private ProcessResult Run(IReadOnlyList<string> arguments, TimeSpan timeout, CancellationToken cancellationToken) =>
        runner.Run(Command(arguments), timeout, cancellationToken);

    private static ProcessResult Require(ProcessResult result, string problem)
    {
        if (result.TimedOut) throw new BackupException(problem + " Docker took too long to answer.");

        if (!result.Succeeded) throw new BackupException(problem + SnapshotScript.Detail(result.StandardError));

        return result;
    }

    private static ProcessStartInfo Command(IReadOnlyList<string> arguments)
    {
        var info = new ProcessStartInfo
        {
            FileName = "docker",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        return info;
    }
}
