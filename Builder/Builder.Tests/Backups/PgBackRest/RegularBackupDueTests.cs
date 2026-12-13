using AwesomeAssertions;
using Builder.Backups.PgBackRest.Models;
using Builder.Backups.PgBackRest.Services;

namespace Builder.Tests.Backups.PgBackRest;

public sealed class RegularBackupDueTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 3, 0, 0, TimeSpan.Zero);

    // A daily run can start a few minutes earlier than last week's full did
    [Fact]
    public void Due_fullAlmostAWeekOld_isFull() =>
        RegularBackup.Due([Full(BackupRepository.Folder, TimeSpan.FromDays(7) - TimeSpan.FromMinutes(10))], [BackupRepository.Folder], Now)
            .Should().Be(BackupKind.Full);

    [Fact]
    public void Due_recentFull_isIncremental() =>
        RegularBackup.Due([Full(BackupRepository.Folder, TimeSpan.FromDays(3))], [BackupRepository.Folder], Now)
            .Should().Be(BackupKind.Incremental);

    // The bucket was added or lost its backups, so it needs a full of its own
    [Fact]
    public void Due_oneRepositoryWithoutFull_isFull() =>
        RegularBackup.Due([Full(BackupRepository.Folder, TimeSpan.FromDays(1))], [BackupRepository.Folder, BackupRepository.Bucket], Now)
            .Should().Be(BackupKind.Full);

    private static RepositoryBackup Full(BackupRepository repository, TimeSpan age) => new()
    {
        Label = "label",
        Kind = BackupKind.Full,
        Repository = repository,
        StartedAt = Now - age,
        FinishedAt = Now - age,
        StoredBytes = 1,
        DatabaseBytes = 1,
    };
}
