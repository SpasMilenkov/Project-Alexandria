using Builder.Backups.Files;
using Builder.Backups.Models;
using Builder.Configuration;

namespace Builder.Backups.Services;

// Makes one backup. It is only saved once the dump has been restored and holds the same rows as the
// database did, and it only gets its final name once every file has arrived intact.
public sealed class DatabaseBackup(IBackupDocker docker, BackupFolders folders, TimeProvider time)
{
    private const string LockFile = "lock";
    private const string RunPrefix = "run-";
    private const long SpareBytes = 512L * 1000 * 1000;

    // Names this machine, since several can save to the same network folder at once.
    private static readonly string PartialPrefix = $".alexandria-partial-{Environment.MachineName}-";

    public BackupResult Run(AlexandriaDatabase database, string? name, string folder,
        Action<BackupStage>? onStage, CancellationToken cancellationToken)
    {
        if (BackupName.Validate(name) is { } nameError) throw new BackupException(nameError);

        if (folders.Validate(folder) is { } folderError) throw new BackupException(folderError);

        if (!database.Running) throw new BackupException($"The database of {database.Project} is not running. Start it first.");

        onStage?.Invoke(BackupStage.Preparing);
        PrivateStorage.CreateFolder(folders.Work);
        using var running = Lock();
        RemoveLeftovers(folder, cancellationToken);

        if (!Directory.Exists(folder)) PrivateStorage.CreateFolder(folder);

        var facts = docker.ReadFacts(database, cancellationToken);
        RequireSpace(facts, folder);
        var work = Path.Combine(folders.Work, RunPrefix + Guid.NewGuid().ToString("N"));

        try
        {
            var finished = Path.Combine(work, "finished");
            PrivateStorage.CreateFolder(finished);

            onStage?.Invoke(BackupStage.Dumping);
            var createdAt = time.GetUtcNow();
            var dump = Path.Combine(work, BackupFiles.DumpEntry);
            DatabaseSnapshot snapshot;

            using (var output = PrivateStorage.CreateFile(dump))
            {
                snapshot = docker.Dump(database, output, cancellationToken);
            }

            onStage?.Invoke(BackupStage.Testing);
            var restored = docker.TestRestore(database, dump, cancellationToken);

            if (RowComparison.FindDifference(snapshot.Tables, restored.Tables) is { } difference)
            {
                throw new BackupException("The restored copy does not match the database, so the backup was not kept. " + difference);
            }

            onStage?.Invoke(BackupStage.Saving);
            BackupFiles.WriteArchive(finished, dump, new BackupManifest
            {
                Name = string.IsNullOrWhiteSpace(name) ? null : name.Trim(),
                Project = database.Project,
                CreatedAt = createdAt,
                BuilderVersion = BuilderVersion.Current,
                PostgresVersion = snapshot.PostgresVersion,
                LatestMigration = snapshot.LatestMigration,
                Tables = snapshot.Tables,
            });
            File.Delete(dump);
            BackupFiles.WriteReadme(finished);
            BackupFiles.WriteChecksums(finished);
            cancellationToken.ThrowIfCancellationRequested();
            var saved = Save(finished, folder, BackupName.FolderFor(database.Project, createdAt, name));

            return new BackupResult
            {
                Folder = saved,
                SizeBytes = Directory.GetFiles(saved).Sum(path => new FileInfo(path).Length),
                Tables = snapshot.Tables.Count,
                Rows = snapshot.Tables.Values.Sum(),
                Warnings = Warnings(facts, saved),
            };
        }
        finally
        {
            if (Directory.Exists(work)) Directory.Delete(work, recursive: true);
        }
    }

    private FileStream Lock()
    {
        try
        {
            return new FileStream(Path.Combine(folders.Work, LockFile), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException)
        {
            throw new BackupException("Another backup is already running. Wait for it to finish.");
        }
    }

    // Safe under the lock: whatever is still here belongs to a run that was killed.
    private void RemoveLeftovers(string folder, CancellationToken cancellationToken)
    {
        docker.RemoveLeftovers(cancellationToken);
        var partial = Directory.Exists(folder) ? Directory.GetDirectories(folder, PartialPrefix + "*") : [];

        // Checking the rest of the name keeps "nas" away from what "nas-2" is still saving.
        var own = partial.Where(path => Guid.TryParseExact(Path.GetFileName(path)[PartialPrefix.Length..], "N", out _));

        foreach (var leftover in Directory.GetDirectories(folders.Work, RunPrefix + "*").Concat(own))
        {
            Directory.Delete(leftover, recursive: true);
        }
    }

    // While testing, the dump, its copy in the test container and the restored rows exist at once.
    private void RequireSpace(DatabaseFacts facts, string folder)
    {
        Require("Docker's disk", facts.DockerFreeBytes, 3 * facts.SizeBytes + SpareBytes);
        Require(folders.Work, folders.FreeBytes(folders.Work), 3 * facts.SizeBytes + SpareBytes);
        Require(folder, folders.FreeBytes(folder), facts.SizeBytes);

        static void Require(string place, long free, long needed)
        {
            if (free >= needed) return;

            throw new BackupException($"Not enough free space for a backup on {place}: " +
                                      $"{BackupText.Size(needed)} needed, {BackupText.Size(free)} free.");
        }
    }

    private static string Save(string finished, string folder, string name)
    {
        var partial = Path.Combine(folder, PartialPrefix + Guid.NewGuid().ToString("N"));
        var final = Path.Combine(folder, name);

        try
        {
            PrivateStorage.CreateFolder(partial);
            BackupFiles.Copy(finished, partial);
            BackupFiles.Verify(partial);
            Directory.Move(partial, final);

            return final;
        }
        finally
        {
            if (Directory.Exists(partial)) Directory.Delete(partial, recursive: true);
        }
    }

    private static List<string> Warnings(DatabaseFacts facts, string saved)
    {
        var warnings = new List<string>();

        if (facts.DataPath is not null && BackupFolders.ShareDisk(facts.DataPath, saved))
        {
            warnings.Add("The backup is on the same disk as the database. Copy it somewhere else too, or both are lost if that disk fails.");
        }

        if (PrivateStorage.IsOpenToOthers(saved))
        {
            warnings.Add("This drive does not support private folders, so anyone who can open it can read the backup.");
        }

        return warnings;
    }
}
