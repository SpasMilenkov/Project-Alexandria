using Builder.Backups;
using Builder.Backups.Models;
using Builder.Backups.PgBackRest.Models;
using Builder.Restores.Models;
using Builder.Restores.Services;
using Builder.Tests.Backups;

namespace Builder.Tests.Restores;

// Records into a list it shares with the other fakes, so the order across them shows.
internal sealed class FakeRestoreDocker(List<string> steps) : IRestoreDocker
{
    public long Free { get; set; } = 10_000_000_000;
    public DatabaseSnapshot Restored { get; set; } = FakeBackupDocker.With(("public.Files", 3), ("public.Tags", 0)) with
    {
        LatestMigration = "20261201000000_Latest",
    };
    public RestorePoint? Point { get; private set; }
    public string? PasswordHashes { get; private set; }
    public string? FailOn { get; set; }

    public (long Used, long Free) MeasureVolume(BackupStack stack, CancellationToken cancellationToken) => (1_000_000, Free);

    public void CopyVolume(BackupStack stack, string source, string target, CancellationToken cancellationToken) =>
        Record(source.StartsWith(stack.DataVolume + "-before-restore-", StringComparison.Ordinal) ? "copy back" : "keep copy", cancellationToken);

    public void RestoreFromRepository(BackupStack stack, string backupContainer, string stanza, RestorePoint point, CancellationToken cancellationToken)
    {
        Point = point;
        Record("pgbackrest restore", cancellationToken);
    }

    public void StartDatabase(BackupStack stack, CancellationToken cancellationToken) => Record("start database", cancellationToken);

    public void LoadDump(BackupStack stack, string archivePath, CancellationToken cancellationToken) =>
        Record(File.Exists(archivePath) ? "load dump" : "load missing dump", cancellationToken);

    public DatabaseSnapshot Report(BackupStack stack, CancellationToken cancellationToken)
    {
        Record("report", cancellationToken);

        return Restored;
    }

    public void ApplyPasswordHashes(BackupStack stack, string hashes, CancellationToken cancellationToken)
    {
        PasswordHashes = hashes;
        Record("apply passwords", cancellationToken);
    }

    public void MarkTimelineForArchiving(BackupStack stack, CancellationToken cancellationToken) => Record("mark timeline", cancellationToken);

    private void Record(string step, CancellationToken cancellationToken)
    {
        steps.Add(step);
        cancellationToken.ThrowIfCancellationRequested();

        if (step == FailOn) throw new BackupException(step + " failed.");
    }
}
