using System.Globalization;
using System.Text;
using Builder.Backups;
using Builder.Backups.Models;
using Builder.Backups.PgBackRest.Models;
using Builder.Backups.PgBackRest.Services;

namespace Builder.Tests.Backups.PgBackRest;

// Records what was done to the stack, in order, and keeps the files written into each volume.
internal sealed class FakePgBackRestDocker : IPgBackRestDocker
{
    public const string Database = "db-1";
    public const string BackupContainer = "backup-1";

    public List<string> Steps { get; } = [];
    public Dictionary<string, IReadOnlyDictionary<string, string>> Volumes { get; } = [];
    public List<(string Label, string Type, int Repository, long Stop)> Saved { get; } = [];
    public BackupSettings? Settings { get; set; }
    public bool StanzaExisted { get; set; }
    public int BackupsPostgresMajor { get; set; } = 18;
    public IReadOnlyList<string> Stanzas { get; set; } = ["alexandria-local"];
    public string? Migration { get; set; } = "20261201000000_Latest";
    public string EnvironmentFile { get; set; } = Path.Combine(Path.GetTempPath(), "no-such-env-file");
    public string? FailOn { get; set; }
    public Exception? Failure { get; set; }

    // Where the status report goes; a folder that cannot exist keeps tests that ignore it from writing anywhere.
    public string WorkingDirectory { get; set; } = "/proc/no-such-source";

    public BackupStack Stack => new()
    {
        Project = "alexandria-local",
        DatabaseContainer = Database,
        ComposeArguments = ["compose"],
        WorkingDirectory = WorkingDirectory,
        EnvironmentFile = EnvironmentFile,
        DataPath = "/var/lib/postgresql/18/docker",
        DatabaseUser = "alexandria",
        Image = "postgres-image",
        PostgresMajor = 18,
        DataVolume = "data",
        ClientVolume = "client",
        ServerVolume = "server",
        RepositorySource = "repository",
        RepositoryIsFolder = false,
    };

    public BackupStack? FindStack(AlexandriaDatabase database, CancellationToken cancellationToken) =>
        HasBackupContainer ? Stack with { DatabaseContainer = database.ContainerId } : null;

    public bool HasBackupContainer { get; set; } = true;

    public string RecreateBackupContainer(BackupStack stack, CancellationToken cancellationToken)
    {
        Record("recreate backup container", cancellationToken);

        return BackupContainer;
    }

    public void SetDataPath(BackupStack stack, string volume, CancellationToken cancellationToken) =>
        Record($"point {volume} at {stack.DatabaseContainer}", cancellationToken);

    public void UpgradeStanza(string backupContainer, string stanza, CancellationToken cancellationToken) => Record("upgrade stanza", cancellationToken);

    public BackupSettings? ReadSettings(BackupStack stack, CancellationToken cancellationToken) => Settings;

    public string StartBackupContainer(BackupStack stack, CancellationToken cancellationToken)
    {
        Record("start backup container", cancellationToken);

        return BackupContainer;
    }

    public string? FindBackupContainer(BackupStack stack, CancellationToken cancellationToken) => BackupContainer;

    public void RestartBackupContainer(string container, CancellationToken cancellationToken) => Record("restart backup container", cancellationToken);

    public void PrepareRepository(BackupStack stack, string folder, CancellationToken cancellationToken) => Record("prepare folder", cancellationToken);

    public void WriteFiles(BackupStack stack, string volume, IReadOnlyDictionary<string, string> files, CancellationToken cancellationToken)
    {
        Record("write " + volume, cancellationToken);
        Volumes[volume] = files;
    }

    public void RemoveFiles(BackupStack stack, string volume, CancellationToken cancellationToken)
    {
        Record("remove " + volume, cancellationToken);
        Volumes.Remove(volume);
    }

    public bool Archiving { get; set; } = true;

    public bool IsArchiving(string databaseContainer, CancellationToken cancellationToken) => Archiving;

    public void SetArchiving(string databaseContainer, string? stanza, CancellationToken cancellationToken) =>
        Record(stanza is null ? "archiving off" : $"archiving on in {databaseContainer}", cancellationToken);

    public string RecreateDatabase(BackupStack stack, CancellationToken cancellationToken)
    {
        Record("recreate database", cancellationToken);

        return Database;
    }

    public void RestartDatabase(string databaseContainer, CancellationToken cancellationToken) => Record("restart database", cancellationToken);

    public int ChangeFileMegabytes { get; set; } = 1;

    public int ReadChangeFileMegabytes(string databaseContainer, CancellationToken cancellationToken) => ChangeFileMegabytes;

    public void ShrinkChangeFiles(BackupStack stack, string databaseContainer, CancellationToken cancellationToken)
    {
        Record("shrink change files", cancellationToken);
        ChangeFileMegabytes = 1;
    }

    public RestoredCopy Restored { get; set; } = new() { ReplayedThrough = "0000000000000010", Migration = "20261201000000_Latest" };

    public RestoredCopy TestRestore(BackupStack stack, string backupContainer, string stanza, BackupRepository repository,
        CancellationToken cancellationToken)
    {
        Record($"test restore from {(int)repository}", cancellationToken);

        return Restored;
    }

    public bool CreateStanza(string backupContainer, string stanza, CancellationToken cancellationToken)
    {
        Record("create stanza", cancellationToken);

        return !StanzaExisted;
    }

    public void Check(string backupContainer, string stanza, CancellationToken cancellationToken) => Record("check", cancellationToken);

    public void DeleteStanza(string backupContainer, string stanza, CancellationToken cancellationToken) => Record("delete stanza", cancellationToken);

    // Recorded and listed by pgBackRest's repository number, the way its report gives it.
    public void Backup(string backupContainer, string stanza, BackupKind kind, BackupRepository repository, string? migration, CancellationToken cancellationToken)
    {
        var type = kind == BackupKind.Full ? "full" : "incr";
        var number = (int)repository;

        Record($"{type} backup into {number}", cancellationToken);
        Saved.Add(($"20261209-0000{Saved.Count:00}F", type, number, 1_765_000_000 + Saved.Count));
    }

    public string Info(string backupContainer, string? stanza, CancellationToken cancellationToken)
    {
        Record("info", cancellationToken);

        if (stanza is null)
        {
            return "[" + string.Join(",", Stanzas.Select(name =>
                $$$"""{"name":"{{{name}}}","repo":[{"key":2,"status":{"code":0,"message":"ok"}}],"status":{"code":0}}""")) + "]";
        }

        var backups = string.Join(",", Saved.Select(backup => string.Create(CultureInfo.InvariantCulture,
            $$$"""{"label":"{{{backup.Label}}}","type":"{{{backup.Type}}}","database":{"id":1,"repo-key":{{{backup.Repository}}}},"timestamp":{"start":{{{backup.Stop - 1}}},"stop":{{{backup.Stop}}}},""") +
            "\"info\":{\"size\":1000,\"repository\":{\"delta\":100,\"size\":100}}}"));

        return new StringBuilder()
            .Append(CultureInfo.InvariantCulture, $$$"""[{"name":"{{{stanza}}}","status":{"code":0},"db":[{"id":1,"repo-key":1,"version":"{{{BackupsPostgresMajor}}}"},{"id":1,"repo-key":2,"version":"{{{BackupsPostgresMajor}}}"}],""")
            .Append(CultureInfo.InvariantCulture, $$$"""
                                                    "backup":[{{{backups}}}]}]
                                                    """)
            .ToString();
    }

    public string? ReadMigration(string databaseContainer, CancellationToken cancellationToken) => Migration;

    public DateTimeOffset? DroppedChange { get; set; }
    public bool LogsUnreadable { get; set; }

    public DateTimeOffset? LastDroppedChange(string databaseContainer, DateTimeOffset since, CancellationToken cancellationToken)
    {
        if (LogsUnreadable) throw new BackupException("Docker could not read the database's log.");

        return DroppedChange > since ? DroppedChange : null;
    }

    private void Record(string step, CancellationToken cancellationToken)
    {
        Steps.Add(step);
        cancellationToken.ThrowIfCancellationRequested();

        if (step == FailOn) throw Failure ?? new BackupException(step + " failed.");
    }
}
