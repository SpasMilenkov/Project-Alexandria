using System.Globalization;
using System.Text.Json;
using Builder.Backups.Models;
using Builder.Backups.PgBackRest.Models;
using Builder.Backups.Services;
using Builder.Common;

namespace Builder.Backups.PgBackRest.Services;

public sealed class PgBackRestDocker(IProcessRunner runner) : IPgBackRestDocker
{

    private const string DatabaseService = "postgres";
    private const string BackupService = PgBackRestConfig.ServiceHost;
    private const string DataRoot = "/var/lib/postgresql";
    private const int MissingFile = 3;
    private const string LockError = "[050]";

    private static readonly TimeSpan LockWait = TimeSpan.FromMinutes(1);

    private static readonly string InspectFormat =
        Line("index .Config.Labels \"com.docker.compose.project.config_files\"") +
        Line("index .Config.Labels \"com.docker.compose.project.working_dir\"") +
        Line("index .Config.Labels \"com.docker.compose.project.environment_file\"") +
        Line(".Image") +
        "{{range .Config.Env}}{{println .}}{{end}}";

    private readonly DockerCli _docker = new(runner);

    internal TimeSpan QueryTimeout { get; init; } = TimeSpan.FromMinutes(1);
    internal TimeSpan StartTimeout { get; init; } = TimeSpan.FromMinutes(2);
    internal TimeSpan BuildTimeout { get; init; } = TimeSpan.FromHours(1);

    // A check waits for a change file to reach every repository for as long as the configuration
    // allows, so stopping it sooner would fail a slow bucket that pgBackRest still accepts.
    internal TimeSpan CheckTimeout { get; init; } = TimeSpan.FromSeconds(PgBackRestConfig.BackupWaitSeconds) + TimeSpan.FromMinutes(1);

    // Only there to end a hang, so a scheduled backup cannot block the next one for good.
    internal TimeSpan BackupTimeout { get; init; } = TimeSpan.FromHours(6);

    public BackupStack? FindStack(AlexandriaDatabase database, CancellationToken cancellationToken)
    {
        var lines = Require(["inspect", "--format", InspectFormat, database.ContainerId], QueryTimeout,
            "Docker could not describe the database container.", cancellationToken).Split('\n').Select(line => line.Trim('\r')).ToArray();
        var files = lines[0].Split(',', StringSplitOptions.RemoveEmptyEntries);
        var environmentFiles = lines[2].Split(',', StringSplitOptions.RemoveEmptyEntries);

        if (files.Length == 0 || lines[1].Length == 0)
        {
            throw new BackupException("Docker does not know which Compose file this database comes from.");
        }

        // Only these three are read, since the rest of the environment holds passwords.
        var environment = lines.Skip(4).Select(line => line.Split('=', 2)).Where(pair => pair.Length == 2)
            .Where(pair => pair[0] is "PGDATA" or "POSTGRES_USER" or "PG_MAJOR")
            .ToDictionary(pair => pair[0], pair => pair[1], StringComparer.Ordinal);

        string[] compose =
        [
            "compose", "--project-name", database.Project, "--project-directory", lines[1],
            .. files.SelectMany(file => new[] { "--file", file }),
            .. environmentFiles.SelectMany(file => new[] { "--env-file", file }),
        ];
        var mounts = ComposeMounts.Read(Require([.. compose, "config", "--format", "json"], QueryTimeout,
            "The Compose file could not be read.", cancellationToken));

        if (mounts is null) return null;

        if (!int.TryParse(environment.GetValueOrDefault("PG_MAJOR"), NumberStyles.None, CultureInfo.InvariantCulture, out var major))
        {
            throw new BackupException("The database did not report its Postgres version.");
        }

        var dataFolder = _docker.Run(["volume", "inspect", "--format", "{{.Mountpoint}}", mounts.DataVolume], QueryTimeout, cancellationToken);

        return new BackupStack
        {
            Project = database.Project,
            DatabaseContainer = database.ContainerId,
            ComposeArguments = compose,
            WorkingDirectory = lines[1],
            EnvironmentFile = environmentFiles.Length > 0 ? environmentFiles[0] : Path.Combine(lines[1], ".env"),
            DataPath = environment.GetValueOrDefault("PGDATA") ?? throw new BackupException("The database did not say where its data is."),
            DatabaseUser = environment.GetValueOrDefault("POSTGRES_USER", "postgres"),
            Image = lines[3],
            PostgresMajor = major,
            DataVolume = mounts.DataVolume,
            DataFolder = dataFolder.Succeeded ? dataFolder.StandardOutput.Trim() : null,
            ClientVolume = mounts.ClientVolume,
            ServerVolume = mounts.ServerVolume,
            RepositorySource = mounts.RepositorySource,
            RepositoryIsFolder = mounts.RepositoryIsFolder,
        };
    }

    public BackupSettings? ReadSettings(BackupStack stack, CancellationToken cancellationToken)
    {
        // Mounting a volume that is missing would create it without Compose's labels.
        if (!VolumeExists(stack.ServerVolume, cancellationToken)) return null;

        var read = _docker.Run(
        [
            .. Helper, "--volume", $"{stack.ServerVolume}:/config:ro", "--entrypoint", "sh", stack.Image, "-c",
            $"test -f /config/{PgBackRestConfig.SettingsFile} || exit {MissingFile}; cat /config/{PgBackRestConfig.SettingsFile}",
        ], QueryTimeout, cancellationToken);

        if (read.ExitCode == MissingFile) return null;

        var json = DockerCli.Require(read, "The backup settings could not be read.").StandardOutput;

        try
        {
            return JsonSerializer.Deserialize(json, PgBackRestJsonContext.Default.BackupSettings);
        }
        catch (JsonException error)
        {
            throw new BackupException("The backup settings are damaged: " + error.Message);
        }
    }

    public string StartBackupContainer(BackupStack stack, CancellationToken cancellationToken)
    {
        Require([.. stack.ComposeArguments, "up", "--detach", "--no-deps", "--pull", "never", BackupService], BuildTimeout,
            "The backup container could not be started.", cancellationToken);

        return FindBackupContainer(stack, cancellationToken) ?? throw new BackupException("The backup container stopped right after it started.");
    }

    // Built again, because a new Postgres version usually comes with a newer pgBackRest.
    public string RecreateBackupContainer(BackupStack stack, CancellationToken cancellationToken)
    {
        Require([.. stack.ComposeArguments, "up", "--detach", "--no-deps", "--build", "--force-recreate", "--pull", "never", BackupService],
            BuildTimeout, "The backup container could not be started on the new version.", cancellationToken);

        return FindBackupContainer(stack, cancellationToken) ?? throw new BackupException("The backup container stopped right after it started.");
    }

    public string? FindBackupContainer(BackupStack stack, CancellationToken cancellationToken)
    {
        var container = Require([.. stack.ComposeArguments, "ps", "--quiet", BackupService], QueryTimeout,
            "Docker could not list the stack's containers.", cancellationToken).Trim();

        return container.Length > 0 ? container : null;
    }

    public void RestartBackupContainer(string container, CancellationToken cancellationToken)
    {
        Require(["restart", container], StartTimeout, "The backup container could not be restarted.", cancellationToken);
    }

    public void PrepareRepository(BackupStack stack, string folder, CancellationToken cancellationToken)
    {
        Require([.. Helper, "--volume", $"{folder}:/repository", "--entrypoint", "sh", stack.Image, "-c",
                "chown postgres:postgres /repository && chmod 700 /repository"], QueryTimeout,
            "The backup folder could not be handed to the database's user.", cancellationToken);
    }

    // The contents reach the helper through the environment of an exec, which neither the host's
    // process list nor `docker inspect` of a container shows.
    public void WriteFiles(BackupStack stack, string volume, IReadOnlyDictionary<string, string> files, CancellationToken cancellationToken)
    {
        var container = "alexandria-backup-helper-" + Guid.NewGuid().ToString("N");
        var environment = new Dictionary<string, string>(StringComparer.Ordinal);
        var script = "set -e\numask 077\nfind /config -mindepth 1 -delete\n";
        var index = 0;

        foreach (var (name, content) in files)
        {
            if (name.Length == 0 || !name.All(character => char.IsAsciiLetterOrDigit(character) || character is '.' or '-'))
            {
                throw new ArgumentException($"{name} cannot name a configuration file.", nameof(files));
            }

            var variable = "ALEXANDRIA_FILE_" + index++;
            environment[variable] = content;
            script += $"printf '%s' \"${variable}\" > /config/{name}\n";
        }

        script += "chown -R postgres:postgres /config\nchmod 700 /config\nchmod 600 /config/*\n";

        try
        {
            Require([.. Helper, "--detach", "--name", container, "--volume", $"{volume}:/config", "--entrypoint", "tail",
                stack.Image, "-f", "/dev/null"], StartTimeout, "A helper container could not be started.", cancellationToken);
            var written = _docker.Run(["exec", .. environment.Keys.SelectMany(key => new[] { "--env", key }), container, "sh", "-c", script],
                QueryTimeout, cancellationToken, environment);

            // Without the detail, which could quote a file.
            if (!written.Succeeded) throw new BackupException("The backup configuration could not be written.");
        }
        finally
        {
            _docker.Run(["rm", "--force", container], QueryTimeout, CancellationToken.None);
        }
    }

    // Edited in place, since the rest of the file holds secrets that are not kept anywhere else. The
    // edit leaves a file owned by root, so it is handed back to Postgres's user.
    public void SetDataPath(BackupStack stack, string volume, CancellationToken cancellationToken)
    {
        if (!stack.DataPath.StartsWith('/') || !stack.DataPath.All(character => char.IsAsciiLetterOrDigit(character) || character is '/' or '_' or '.' or '-'))
        {
            throw new BackupException($"The database's data folder {stack.DataPath} cannot be written into the backup configuration.");
        }

        var file = $"/config/{PgBackRestConfig.ConfigFile}";

        Require([.. Helper, "--volume", $"{volume}:/config", "--entrypoint", "sh", stack.Image, "-c",
                $"set -e; sed -i \"s|^pg1-path=.*|pg1-path=$1|\" {file}; chown postgres:postgres {file}; chmod 600 {file}", "sh", stack.DataPath],
            QueryTimeout, "The backup configuration could not be pointed at the new database.", cancellationToken);
    }

    public void RemoveFiles(BackupStack stack, string volume, CancellationToken cancellationToken)
    {
        if (!VolumeExists(volume, cancellationToken)) return;

        Require([.. Helper, "--volume", $"{volume}:/config", "--entrypoint", "find", stack.Image, "/config", "-mindepth", "1", "-delete"],
            QueryTimeout, "The backup configuration could not be removed.", cancellationToken);
    }

    public bool IsArchiving(string databaseContainer, CancellationToken cancellationToken) =>
        Require(["exec", databaseContainer, "sh", "-c", Psql("--command=\"SHOW archive_mode\"")], QueryTimeout,
            "The database did not say whether it archives its changes.", cancellationToken).Trim() == "on";

    // ALTER SYSTEM cannot run inside a transaction, so each statement is a command of its own.
    public void SetArchiving(string databaseContainer, string? stanza, CancellationToken cancellationToken)
    {
        string[] statements = stanza is null
            ? ["ALTER SYSTEM RESET archive_mode", "ALTER SYSTEM RESET archive_command", "ALTER SYSTEM RESET archive_timeout"]
            :
            [
                "ALTER SYSTEM SET archive_mode = 'on'",
                $"ALTER SYSTEM SET archive_command = '{PgBackRestConfig.ArchiveCommand(PgBackRestConfig.Stanza(stanza))}'",
                $"ALTER SYSTEM SET archive_timeout = '{PgBackRestConfig.ArchiveTimeoutSeconds}'",
            ];

        Require(["exec", databaseContainer, "sh", "-c", Psql("--command=\"$1\" --command=\"$2\" --command=\"$3\""), "sh", .. statements],
            QueryTimeout, "The database's archiving settings could not be changed.", cancellationToken);
    }

    public string RecreateDatabase(BackupStack stack, CancellationToken cancellationToken)
    {
        Require([.. stack.ComposeArguments, "up", "--detach", "--no-deps", "--no-build", "--pull", "never", DatabaseService], StartTimeout,
            "The database could not be started with its new mounts.", cancellationToken);
        var container = Require([.. stack.ComposeArguments, "ps", "--quiet", DatabaseService], QueryTimeout,
            "The database container could not be found.", cancellationToken).Trim();

        if (container.Length == 0) throw new BackupException("The database stopped right after it started.");

        _docker.WaitForDatabase(container, "The database", StartTimeout, cancellationToken);

        return container;
    }

    public void RestartDatabase(string databaseContainer, CancellationToken cancellationToken)
    {
        Require(["restart", "--time", "60", databaseContainer], StartTimeout, "The database could not be restarted.", cancellationToken);
        _docker.WaitForDatabase(databaseContainer, "The database", StartTimeout, cancellationToken);
    }

    public int ReadChangeFileMegabytes(string databaseContainer, CancellationToken cancellationToken)
    {
        var value = Require(["exec", databaseContainer, "sh", "-c", Psql("--command=\"SELECT pg_size_bytes(current_setting('wal_segment_size')) / 1048576\"")],
            QueryTimeout, "The database did not say how large its change files are.", cancellationToken).Trim();

        return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var megabytes)
            ? megabytes
            : throw new BackupException($"The database gave \"{value}\" as the size of its change files.");
    }

    // pg_resetwal only works on a database that was shut down cleanly, and refuses otherwise.
    public void ShrinkChangeFiles(BackupStack stack, string databaseContainer, CancellationToken cancellationToken)
    {
        Require(["stop", "--time", "60", databaseContainer], StartTimeout, "The database could not be stopped to make its change files smaller.",
            cancellationToken);
        BackupException? failed = null;

        try
        {
            Require([.. Helper, "--volumes-from", databaseContainer, "--user", "postgres", "--entrypoint", "pg_resetwal", stack.Image,
                    $"--wal-segsize={PgBackRestConfig.ChangeFileMegabytes}", stack.DataPath],
                QueryTimeout, "The database's change files could not be made smaller.", cancellationToken);
        }
        catch (BackupException error)
        {
            failed = error;
        }

        // Started again either way, since the database must come back whether or not the switch worked.
        Require(["start", databaseContainer], StartTimeout, "The database could not be started again.", CancellationToken.None);
        _docker.WaitForDatabase(databaseContainer, "The database", StartTimeout, CancellationToken.None);

        if (failed is not null) throw failed;
    }

    public RestoredCopy TestRestore(BackupStack stack, string backupContainer, string stanza, BackupRepository repository,
        CancellationToken cancellationToken)
    {
        var name = "alexandria-test-restore-" + Guid.NewGuid().ToString("N");
        var label = $"{PgBackRestCli.HelperLabel}={Environment.UserName}";

        // The folder needs no network. The bucket is reached the way the backup container reaches it,
        // and the copy listens on no port there.
        var network = repository == BackupRepository.Folder ? "none" : "container:" + backupContainer;

        Require(["volume", "create", "--label", label, name], QueryTimeout, "Docker could not create a volume for the test restore.", cancellationToken);

        try
        {
            // A new volume starts with the image's folder, which Postgres's user may write into.
            var output = Require(
            [
                "run", "--rm", "--pull", "never", "--name", name, "--label", label, "--user", "postgres", "--network", network,
                "--volume", $"{name}:{DataRoot}",
                "--volume", $"{stack.ServerVolume}:{PgBackRestConfig.ConfigFolder}:ro",
                "--volume", $"{stack.RepositorySource}:{PgBackRestConfig.RepositoryRoot}:ro",
                "--entrypoint", "sh", stack.Image, "-c", TestRestoreScript, "sh",
                stanza, PgBackRestConfig.Number(repository), stack.DataPath, stack.DatabaseUser,
            ], BackupTimeout, "The copy could not be restored or checked.", cancellationToken);

            return ReadRestoredCopy(output);
        }
        finally
        {
            // Not cancellable, since this is what removes the copy after a cancel or a timeout.
            RemoveQuietly(["rm", "--force", name], name);
            RemoveQuietly(["volume", "rm", "--force", name], name);
        }
    }

    // Recovery ends without an error at a missing change file, so the script reports which file it
    // ended in for a comparison with the repository's newest. Settings from the copy's real
    // configuration still apply, except that it archives nothing and listens on no port.
    private const string TestRestoreScript =
        """
        set -eu
        stanza=$1 repo=$2 data=$3 user=$4
        pgbackrest --stanza="$stanza" --repo="$repo" --archive-mode=off \
          --recovery-option="restore_command=pgbackrest --stanza=$stanza --repo=$repo archive-get %f \"%p\"" restore
        log=/tmp/postgres.log
        if ! pg_ctl --pgdata="$data" --log="$log" --wait --timeout=600 \
          --options="-c listen_addresses='' -c unix_socket_directories=/tmp -c archive_mode=off" start > /dev/null; then
          tail -n 3 "$log" >&2
          exit 1
        fi
        q() { psql --no-psqlrc --no-align --tuples-only --set=ON_ERROR_STOP=1 --host=/tmp --username="$user" --dbname="$1" --command="$2"; }
        while [ "$(q postgres 'SELECT pg_is_in_recovery()')" != f ]; do
          if ! pg_ctl --pgdata="$data" status > /dev/null; then
            tail -n 3 "$log" >&2
            exit 1
          fi
          sleep 1
        done
        echo "alexandria-replayed:$(q postgres 'SELECT pg_walfile_name(pg_last_wal_replay_lsn())')"
        for database in $(q postgres 'SELECT datname FROM pg_database WHERE datallowconn'); do
          if [ "$(q "$database" "SELECT to_regclass('public.\"__EFMigrationsHistory\"') IS NOT NULL")" = t ]; then
            echo "alexandria-migration:$(q "$database" 'SELECT max("MigrationId") FROM public."__EFMigrationsHistory"')"
          fi
        done
        if ! pg_amcheck --host=/tmp --username="$user" --all --install-missing > /tmp/amcheck.log 2>&1; then
          tail -n 3 /tmp/amcheck.log >&2
          echo "pg_amcheck found damaged tables or indexes in the restored copy." >&2
          exit 1
        fi
        """;

    private const string ReplayedMarker = "alexandria-replayed:";
    private const string MigrationMarker = "alexandria-migration:";

    // Change file names are the timeline, then the position, in eight hex digits each.
    internal static RestoredCopy ReadRestoredCopy(string output)
    {
        const int nameLength = 24;
        const int timelineLength = 8;
        var lines = output.Split('\n', StringSplitOptions.TrimEntries);
        var replayed = lines.Where(line => line.StartsWith(ReplayedMarker, StringComparison.Ordinal)).Select(line => line[ReplayedMarker.Length..]).LastOrDefault();

        if (replayed is not { Length: nameLength })
        {
            throw new BackupException("The test restore did not say how far its copy got.");
        }

        var migration = lines.Where(line => line.StartsWith(MigrationMarker, StringComparison.Ordinal))
            .Select(line => line[MigrationMarker.Length..])
            .Where(value => value.Length > 0)
            .Max(StringComparer.Ordinal);

        return new RestoredCopy { ReplayedThrough = replayed[timelineLength..], Migration = migration };
    }

    private void RemoveQuietly(IReadOnlyList<string> arguments, string name)
    {
        var removed = _docker.Run(arguments, QueryTimeout, CancellationToken.None);

        if (!removed.Succeeded && !removed.StandardError.Contains("No such", StringComparison.Ordinal))
        {
            System.Diagnostics.Trace.TraceWarning($"The test restore's {name} could not be removed: {removed.StandardError.Trim()}");
        }
    }

    public bool CreateStanza(string backupContainer, string stanza, CancellationToken cancellationToken)
    {
        // Asked before, from the report, since the command's own wording could change between versions.
        var isNew = PgBackRestInfo.IsNew(Info(backupContainer, stanza, cancellationToken), stanza);

        WhenUnlocked(() => PgBackRest(backupContainer, ["--stanza=" + stanza, "stanza-create"], QueryTimeout,
            "pgBackRest could not prepare the repositories.", cancellationToken), cancellationToken);

        return isNew;
    }

    public void UpgradeStanza(string backupContainer, string stanza, CancellationToken cancellationToken) =>
        WhenUnlocked(() => PgBackRest(backupContainer, ["--stanza=" + stanza, "stanza-upgrade"], StartTimeout,
            "pgBackRest could not move the backups to the new Postgres version.", cancellationToken), cancellationToken);

    public void Check(string backupContainer, string stanza, CancellationToken cancellationToken) =>
        WhenUnlocked(() => PgBackRest(backupContainer, ["--stanza=" + stanza, "check"], CheckTimeout,
            "The database's changes do not reach the backups.", cancellationToken), cancellationToken);

    // Right after a start or a restore the database sends its waiting changes, and while it does,
    // pgBackRest refuses these commands with a lock error instead of waiting.
    private string WhenUnlocked(Func<string> command, CancellationToken cancellationToken)
    {
        var waited = System.Diagnostics.Stopwatch.StartNew();

        while (true)
        {
            try
            {
                return command();
            }
            catch (BackupException error) when (error.Message.Contains(LockError, StringComparison.Ordinal) && waited.Elapsed < LockWait)
            {
                System.Diagnostics.Trace.TraceInformation($"pgBackRest is busy, trying again: {error.Message}");
                cancellationToken.WaitHandle.WaitOne(TimeSpan.FromSeconds(2));
                cancellationToken.ThrowIfCancellationRequested();
            }
        }
    }

    // Removes only what pgBackRest keeps for this stanza. It refuses while archiving could still
    // write, so it is stopped for the moment.
    public void DeleteStanza(string backupContainer, string stanza, CancellationToken cancellationToken)
    {
        PgBackRest(backupContainer, ["--stanza=" + stanza, "stop"], QueryTimeout, "pgBackRest could not be paused.", cancellationToken);

        try
        {
            PgBackRest(backupContainer, ["--stanza=" + stanza, "--force", "stanza-delete"], StartTimeout,
                "The unfinished backups could not be removed.", cancellationToken);
        }
        finally
        {
            // A failure here must not hide the one above. A stop that stays makes pgBackRest name it
            // in the next command's error.
            try
            {
                PgBackRest(backupContainer, ["--stanza=" + stanza, "start"], QueryTimeout, "pgBackRest could not be started again.", CancellationToken.None);
            }
            catch (BackupException error)
            {
                System.Diagnostics.Trace.TraceWarning($"pgBackRest stays stopped for {stanza}: {error.Message}");
            }
        }
    }

    public void Backup(string backupContainer, string stanza, BackupKind kind, BackupRepository repository, string? migration, CancellationToken cancellationToken)
    {
        var arguments = new List<string>
        {
            "--stanza=" + stanza,
            "--type=" + (kind == BackupKind.Full ? "full" : "incr"),
            "--repo=" + PgBackRestConfig.Number(repository),
        };

        if (migration is not null) arguments.Add($"--annotation={PgBackRestInfo.MigrationAnnotation}={migration}");

        arguments.Add("backup");
        PgBackRest(backupContainer, arguments, BackupTimeout, "The backup failed.", cancellationToken);
    }

    public string Info(string backupContainer, string? stanza, CancellationToken cancellationToken)
    {
        string[] scope = stanza is null ? [] : ["--stanza=" + stanza];

        return PgBackRest(backupContainer, [.. scope, "--output=json", "info"], StartTimeout, "pgBackRest could not list the backups.", cancellationToken);
    }

    // In a container of its own with the backup container's mounts and network, because removing it
    // ends pgBackRest, while a docker exec that is stopped leaves pgBackRest running with its lock.
    // The image is the backup container's, so the pgBackRest version matches its server.
    private string PgBackRest(string backupContainer, IReadOnlyList<string> arguments, TimeSpan timeout, string problem,
        CancellationToken cancellationToken)
    {
        var image = Require(["inspect", "--format", "{{.Image}}", backupContainer], QueryTimeout,
            "Docker could not describe the backup container.", cancellationToken).Trim();
        var container = "alexandria-pgbackrest-" + Guid.NewGuid().ToString("N");

        try
        {
            return Require(
            [
                "run", "--rm", "--pull", "never", "--name", container, "--label", $"{PgBackRestCli.HelperLabel}={Environment.UserName}",
                "--user", "postgres", "--network", "container:" + backupContainer, "--volumes-from", backupContainer,
                "--entrypoint", "pgbackrest", image, .. arguments,
            ], timeout, problem, cancellationToken);
        }
        finally
        {
            // Not cancellable, since this is what stops pgBackRest after a cancel or a timeout.
            var removed = _docker.Run(["rm", "--force", container], QueryTimeout, CancellationToken.None);

            if (!removed.Succeeded && !removed.StandardError.Contains("No such container", StringComparison.Ordinal))
            {
                System.Diagnostics.Trace.TraceWarning($"The pgBackRest container {container} could not be removed: {removed.StandardError.Trim()}");
            }
        }
    }

    public DateTimeOffset? LastDroppedChange(string databaseContainer, DateTimeOffset since, CancellationToken cancellationToken)
    {
        var logs = DockerCli.Require(_docker.Run(
                ["logs", "--timestamps", "--since", since.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture), databaseContainer],
                QueryTimeout, cancellationToken), "Docker could not read the database's log.");

        // pgBackRest writes its warning to standard output, Postgres its own lines to standard error.
        return PgBackRestLog.LastDroppedChange(logs.StandardOutput + "\n" + logs.StandardError);
    }

    public string? ReadMigration(string databaseContainer, CancellationToken cancellationToken)
    {
        const string script =
            """
            SELECT to_regclass('public."__EFMigrationsHistory"') IS NOT NULL AS has_migrations \gset
            \if :has_migrations
            SELECT max("MigrationId") FROM public."__EFMigrationsHistory";
            \endif

            """;
        var migration = Require(["exec", databaseContainer, .. SnapshotScript.Command(script)], QueryTimeout,
            "The database did not say which version it is at.", cancellationToken).Trim();

        return migration.Length > 0 ? migration : null;
    }

    private bool VolumeExists(string volume, CancellationToken cancellationToken) =>
        Require(["volume", "ls", "--quiet", "--filter", $"name=^{volume}$"], QueryTimeout,
            "Docker could not list its volumes.", cancellationToken).Trim().Length > 0;

    private static string[] Helper => PgBackRestCli.Helper;

    private static string Psql(string commands) =>
        "psql --no-psqlrc --no-align --tuples-only --set=ON_ERROR_STOP=1 --username=\"${POSTGRES_USER:-postgres}\" " +
        "--dbname=\"${POSTGRES_DB:-${POSTGRES_USER:-postgres}}\" " + commands;

    private string Require(IReadOnlyList<string> arguments, TimeSpan timeout, string problem, CancellationToken cancellationToken) =>
        PgBackRestCli.Require(_docker, arguments, timeout, problem, cancellationToken);

    private static string Line(string expression) => "{{println (" + expression + ")}}";
}
