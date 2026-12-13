using AwesomeAssertions;
using Builder.Backups;
using Builder.Backups.PgBackRest.Models;
using Builder.Backups.PgBackRest.Services;
using Builder.Restores.Services;

namespace Builder.Tests.Restores;

public sealed class TestRestoreTests
{
    private static readonly RepositoryBackup Newest = new()
    {
        Label = "20261212-010000F",
        Kind = BackupKind.Full,
        Repository = BackupRepository.Folder,
        StartedAt = DateTimeOffset.UnixEpoch,
        FinishedAt = DateTimeOffset.UnixEpoch,
        StoredBytes = 1,
        DatabaseBytes = 1,
        Migration = "20261201000000_Latest",
    };

    // Recovery ends without an error at a missing file, so only the comparison catches the gap
    [Fact]
    public void Check_copyStoppedBeforeTheNewestChangeFile_failsForTheGap()
    {
        var copy = new RestoredCopy { ReplayedThrough = "00000000000000F1", Migration = Newest.Migration };

        var check = () => TestRestore.Check(Newest, "00000000000000F2", copy);

        check.Should().Throw<BackupException>().WithMessage("*00000000000000F1*missing or damaged*");
    }

    [Fact]
    public void Check_copyReachedTheNewestChangeFile_passes()
    {
        var copy = new RestoredCopy { ReplayedThrough = "00000000000000F2", Migration = Newest.Migration };

        var check = () => TestRestore.Check(Newest, "00000000000000F2", copy);

        check.Should().NotThrow();
    }

    [Fact]
    public void Check_copyOlderThanItsBackup_fails()
    {
        var copy = new RestoredCopy { ReplayedThrough = "00000000000000F2", Migration = "20261101000000_Older" };

        var check = () => TestRestore.Check(Newest, null, copy);

        check.Should().Throw<BackupException>().WithMessage("*20261101000000_Older*older than*");
    }

    [Fact]
    public void IsDue_lastTestThirteenAndAHalfDaysAgo_isDue()
    {
        var now = DateTimeOffset.UtcNow;

        TestRestore.IsDue(now.AddDays(-13.5), now).Should().BeTrue();
        TestRestore.IsDue(now.AddDays(-13), now).Should().BeFalse();
        TestRestore.IsDue(null, now).Should().BeTrue();
    }

    // As pgBackRest 2.60 lists one repository that went through a Postgres upgrade
    [Fact]
    public void NewestChangeFile_upgradedStanza_isTheCurrentVersionsWithoutTimeline()
    {
        const string json =
            """
            [{"name":"alexandria-dev","status":{"code":0},
              "db":[{"id":1,"repo-key":1,"version":"17"},{"id":2,"repo-key":1,"version":"18"},{"id":1,"repo-key":2,"version":"18"}],
              "archive":[
                {"database":{"id":1,"repo-key":1},"id":"17-1","max":"0000000100000000000000FF","min":"000000010000000000000001"},
                {"database":{"id":2,"repo-key":1},"id":"18-2","max":"0000000200000000000000F2","min":"000000010000000000000004"},
                {"database":{"id":1,"repo-key":2},"id":"18-1","max":"000000020000000000000099","min":"000000010000000000000004"}],
              "backup":[]}]
            """;

        PgBackRestInfo.NewestChangeFile(json, "alexandria-dev", BackupRepository.Folder).Should().Be("00000000000000F2");
        PgBackRestInfo.NewestChangeFile(json, "alexandria-dev", BackupRepository.Bucket).Should().Be("0000000000000099");
    }

    [Fact]
    public void ReadRestoredCopy_scriptOutputAmongPgBackRestLines_findsBothMarkers()
    {
        const string output =
            """
            2026-12-12 17:37:10.364 P00   INFO: restore command end: completed successfully
            alexandria-replayed:0000000200000000000000F2
            alexandria-migration:
            alexandria-migration:20261201000000_Latest
            """;

        var copy = PgBackRestDocker.ReadRestoredCopy(output);

        copy.Should().Be(new RestoredCopy { ReplayedThrough = "00000000000000F2", Migration = "20261201000000_Latest" });
    }
}
