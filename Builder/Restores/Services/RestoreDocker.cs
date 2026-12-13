using System.Diagnostics;
using System.Globalization;
using Builder.Backups;
using Builder.Backups.Files;
using Builder.Backups.Models;
using Builder.Backups.PgBackRest.Models;
using Builder.Backups.PgBackRest.Services;
using Builder.Backups.Services;
using Builder.Common;
using Builder.Restores.Models;

namespace Builder.Restores.Services;

public sealed class RestoreDocker(IProcessRunner runner) : IRestoreDocker
{
    private const string ArchiveInContainer = "/tmp/database.tar";

    private readonly DockerCli _docker = new(runner);

    internal TimeSpan QueryTimeout { get; init; } = TimeSpan.FromMinutes(1);
    internal TimeSpan StartTimeout { get; init; } = TimeSpan.FromMinutes(2);
    internal TimeSpan TransferTimeout { get; init; } = TimeSpan.FromHours(2);

    // Replaying a day of busy WAL can take a while.
    internal TimeSpan RecoveryTimeout { get; init; } = TimeSpan.FromHours(1);

    public (long Used, long Free) MeasureVolume(BackupStack stack, CancellationToken cancellationToken)
    {
        var lines = Require([.. Helper, "--volume", $"{stack.DataVolume}:/data:ro", "--entrypoint", "sh", stack.Image, "-c",
                "du -sk /data | cut -f1 && df -Pk /data | tail -n 1"], TransferTimeout, "The database's size could not be measured.", cancellationToken)
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var disk = lines.Length == 2 ? lines[1].Split(' ', StringSplitOptions.RemoveEmptyEntries) : [];

        if (disk.Length < 4 ||
            !long.TryParse(lines[0], NumberStyles.None, CultureInfo.InvariantCulture, out var usedKb) ||
            !long.TryParse(disk[3], NumberStyles.None, CultureInfo.InvariantCulture, out var freeKb))
        {
            throw new BackupException("The database's size and free space could not be read.");
        }

        return (usedKb * 1024, freeKb * 1024);
    }

    public void CopyVolume(BackupStack stack, string source, string target, CancellationToken cancellationToken)
    {
        Require([.. Helper, "--volume", $"{source}:/source:ro", "--volume", $"{target}:/target", "--entrypoint", "sh", stack.Image, "-c",
            "find /target -mindepth 1 -delete && cp -a /source/. /target/"], TransferTimeout, $"The volume {source} could not be copied to {target}.", cancellationToken);
    }

    // In a container that shares the backup container's network, which reaches the bucket, and its
    // configuration, which holds the passphrase. The data volume is only writable in here.
    public void RestoreFromRepository(BackupStack stack, string backupContainer, string stanza, RestorePoint point, CancellationToken cancellationToken)
    {
        var container = "alexandria-restore-" + Guid.NewGuid().ToString("N");
        var arguments = new List<string>
        {
            "run", "--rm", "--pull", "never", "--name", container, "--label", $"{PgBackRestCli.HelperLabel}={Environment.UserName}",
            "--user", "postgres", "--network", "container:" + backupContainer,
            "--volume", $"{stack.DataVolume}:/var/lib/postgresql",
            "--volume", $"{stack.ServerVolume}:{PgBackRestConfig.ConfigFolder}:ro",
            "--volume", $"{stack.RepositorySource}:{PgBackRestConfig.RepositoryRoot}",
            "--entrypoint", "pgbackrest", stack.Image, "--stanza=" + stanza, "--delta",
            // The restored database must not send its new timeline to the backups before the
            // restore is known to stand, or one that is rolled back leaves that timeline behind.
            "--archive-mode=off",
        };

        arguments.AddRange(Target(point));

        if (point.Repository is { } repository) arguments.Add("--repo=" + PgBackRestConfig.Number(repository));

        arguments.Add("restore");

        try
        {
            PgBackRestCli.Require(_docker, arguments, TransferTimeout, "pgBackRest could not restore the backup.", cancellationToken);
        }
        finally
        {
            _docker.Run(["rm", "--force", container], QueryTimeout, CancellationToken.None);
        }
    }

    public void StartDatabase(BackupStack stack, CancellationToken cancellationToken)
    {
        Require(["start", stack.DatabaseContainer], StartTimeout, "The database could not be started.", cancellationToken);
        _docker.WaitForDatabase(stack.DatabaseContainer, "The database", RecoveryTimeout, cancellationToken);

        // With hot standby on, Postgres answers read-only queries before recovery has finished.
        var waited = Stopwatch.StartNew();

        while (Query(stack, "SELECT pg_is_in_recovery()", cancellationToken) != "f")
        {
            if (waited.Elapsed > RecoveryTimeout) throw new BackupException("The database did not finish recovering.");

            cancellationToken.WaitHandle.WaitOne(TimeSpan.FromSeconds(1));
            cancellationToken.ThrowIfCancellationRequested();
        }
    }

    public void LoadDump(BackupStack stack, string archivePath, CancellationToken cancellationToken)
    {
        const string load =
            "psql --no-psqlrc --set=ON_ERROR_STOP=1 --username=\"$POSTGRES_USER\" --dbname=postgres " +
            "--command=\"DROP DATABASE \\\"$POSTGRES_DB\\\" WITH (FORCE)\" --command=\"CREATE DATABASE \\\"$POSTGRES_DB\\\"\" && " +
            "tar xOf " + ArchiveInContainer + " " + BackupFiles.DumpEntry + " | pg_restore --exit-on-error --no-owner --no-privileges " +
            "--username=\"$POSTGRES_USER\" --dbname=\"$POSTGRES_DB\" && " +
            "vacuumdb --quiet --analyze-only --username=\"$POSTGRES_USER\" --dbname=\"$POSTGRES_DB\"; " +
            "status=$?; rm -f " + ArchiveInContainer + "; exit $status";

        Require(["cp", "--quiet", archivePath, $"{stack.DatabaseContainer}:{ArchiveInContainer}"], TransferTimeout,
            "The backup could not be copied into the database container.", cancellationToken);
        Require(["exec", stack.DatabaseContainer, "sh", "-c", load], TransferTimeout, "The backup could not be loaded.", cancellationToken);
    }

    public DatabaseSnapshot Report(BackupStack stack, CancellationToken cancellationToken)
    {
        var report = DockerCli.Require(_docker.Run(["exec", stack.DatabaseContainer, .. SnapshotScript.Command(SnapshotScript.Report)],
            TransferTimeout, cancellationToken), "The restored database could not be read.");

        return SnapshotScript.Parse(report.StandardError);
    }

    public void ApplyPasswordHashes(BackupStack stack, string hashes, CancellationToken cancellationToken) =>
        PasswordHashes.Apply(_docker, stack.DatabaseContainer, hashes, QueryTimeout, cancellationToken);

    // Postgres only queues a timeline's history file for archiving when archiving is on as the
    // timeline starts. Without it in the backups, a later restore could pick the same timeline
    // number again and clash with this one's change files.
    public void MarkTimelineForArchiving(BackupStack stack, CancellationToken cancellationToken)
    {
        var timeline = Query(stack, "SELECT substr(pg_walfile_name(pg_current_wal_lsn()), 1, 8)", cancellationToken);

        if (timeline.Length != 8 || !timeline.All(char.IsAsciiHexDigitUpper)) throw new BackupException("The database did not report its timeline.");

        Require(["exec", "--user", "postgres", stack.DatabaseContainer, "sh", "-c",
                "test ! -f \"$PGDATA/pg_wal/$1.history\" || touch \"$PGDATA/pg_wal/archive_status/$1.history.ready\"", "sh", timeline],
            QueryTimeout, "The restored timeline could not be handed to the backups.", cancellationToken);
    }

    private static string[] Target(RestorePoint point) => point.Kind switch
    {
        RestorePointKind.Backup => ["--set=" + point.Label, "--type=immediate", "--target-action=promote"],
        RestorePointKind.Time =>
        [
            "--type=time", "--target=" + point.Time!.Value.ToUniversalTime().ToString("yyyy-MM-dd HH:mm:ss'+00'", CultureInfo.InvariantCulture),
            "--target-action=promote",
        ],
        _ => [],
    };

    private string Query(BackupStack stack, string query, CancellationToken cancellationToken) =>
        Require(["exec", stack.DatabaseContainer, "sh", "-c",
                "psql --no-psqlrc --no-align --tuples-only --username=\"${POSTGRES_USER:-postgres}\" " +
                "--dbname=\"${POSTGRES_DB:-${POSTGRES_USER:-postgres}}\" --command=\"$1\"", "sh", query],
            QueryTimeout, "The database did not answer.", cancellationToken).Trim();

    private static string[] Helper => PgBackRestCli.Helper;

    private string Require(IReadOnlyList<string> arguments, TimeSpan timeout, string problem, CancellationToken cancellationToken) =>
        DockerCli.Require(_docker.Run(arguments, timeout, cancellationToken), problem).StandardOutput;
}
