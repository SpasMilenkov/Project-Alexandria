using Builder.Backups;
using Builder.Backups.Models;
using Builder.Backups.PgBackRest;
using Builder.Backups.PgBackRest.Models;
using Builder.Backups.PgBackRest.Services;

namespace Builder.Restores.Services;

// Restores each copy's latest point into a throwaway database and checks it, so backups that
// cannot be restored show up while older ones are still kept.
public sealed class TestRestore(IPgBackRestDocker backups, IRestoreDocker docker, RegularBackup regular)
{
    // Well inside the 21 days of retention. The half day of slack lets a daily run at the same hour
    // count a test from two weeks ago, even when it starts a little earlier than that one did.
    private static readonly TimeSpan Every = TimeSpan.FromDays(14) - TimeSpan.FromHours(12);

    // Room for the copy's own change files on top of the database it restores.
    private const long SpareBytes = 512L * 1000 * 1000;

    public static bool IsDue(DateTimeOffset? lastSucceeded, DateTimeOffset now) => lastSucceeded is null || now - lastSucceeded >= Every;

    // Each copy is tried even when another fails. Returns the backup each copy was restored from.
    public IReadOnlyList<RepositoryBackup> Run(AlexandriaDatabase database, Action<BackupRepository>? onRepository, CancellationToken cancellationToken)
    {
        var (stack, settings, container, info) = Prepare(database, cancellationToken);
        var saved = PgBackRestInfo.Backups(info, settings.Stanza);
        var restored = new List<RepositoryBackup>();
        var problems = new List<string>();
        var failed = false;

        foreach (var repository in RegularBackup.Repositories(settings))
        {
            onRepository?.Invoke(repository);

            try
            {
                restored.Add(Test(stack, settings.Stanza, container, repository, saved, info, cancellationToken));
            }
            catch (BackupException error)
            {
                problems.Add($"{PgBackRestText.Repository(repository)}: {error.Message}");
                failed |= !error.Inconclusive;
            }
        }

        if (problems.Count == 0) return restored;

        if (failed) throw new BackupException("The test restore failed. " + string.Join(" ", problems));

        throw new BackupException("The test restore could not run. " + string.Join(" ", problems)) { Inconclusive = true };
    }

    // Nothing is restored before this succeeds, so its failures say nothing about the backups.
    private (BackupStack Stack, BackupSettings Settings, string Container, string Info) Prepare(AlexandriaDatabase database,
        CancellationToken cancellationToken)
    {
        try
        {
            var (stack, settings, container) = regular.Open(database, cancellationToken);

            return (stack, settings, container, backups.Info(container, settings.Stanza, cancellationToken));
        }
        catch (Exception error) when (BackupException.Explains(error))
        {
            throw new BackupException("The test restore could not run. " + error.Message) { Inconclusive = true };
        }
    }

    private RepositoryBackup Test(BackupStack stack, string stanza, string container, BackupRepository repository, IReadOnlyList<RepositoryBackup> saved,
        string info, CancellationToken cancellationToken)
    {
        var newest = saved.Where(backup => backup.Repository == repository).MaxBy(backup => backup.FinishedAt)
                     ?? throw new BackupException("It has no backup to restore yet.") { Inconclusive = true };
        var (used, free) = docker.MeasureVolume(stack, cancellationToken);

        if (free < used + SpareBytes)
        {
            throw new BackupException($"Not enough free space on Docker's disk for a copy of the database: {BackupText.Size(used + SpareBytes)} needed, " +
                                      $"{BackupText.Size(free)} free.")
            {
                Inconclusive = true,
            };
        }

        // Read before the restore, since the copy only reaches further when more arrives meanwhile.
        var newestChangeFile = PgBackRestInfo.NewestChangeFile(info, stanza, repository);
        Check(newest, newestChangeFile, backups.TestRestore(stack, container, stanza, repository, cancellationToken));

        return newest;
    }

    internal static void Check(RepositoryBackup newest, string? newestChangeFile, RestoredCopy copy)
    {
        if (newestChangeFile is not null && string.CompareOrdinal(copy.ReplayedThrough, newestChangeFile) < 0)
        {
            throw new BackupException($"The copy stopped at change file {copy.ReplayedThrough}, before the newest one, {newestChangeFile}. " +
                                      "One in between is missing or damaged, so the time after it cannot be restored.");
        }

        if (newest.Migration is null) return;

        if (copy.Migration is null || string.CompareOrdinal(copy.Migration, newest.Migration) < 0)
        {
            throw new BackupException($"The copy is at migration {copy.Migration ?? "none"}, older than its newest backup at {newest.Migration}.");
        }
    }
}
