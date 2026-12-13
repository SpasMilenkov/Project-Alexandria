using AwesomeAssertions;
using Builder.Backups.PgBackRest.Models;
using Builder.Backups.PgBackRest.Services;
using Builder.Backups.Status;

namespace Builder.Tests.Backups.Status;

public sealed class BackupStatusTests
{
    private static readonly TimeZoneInfo Sofia = TimeZoneInfo.FindSystemTimeZoneById("Europe/Sofia");

    [Fact]
    public void NextRun_beforeTodaysTime_isToday() =>
        BackupStatusReporter.NextRun(new TimeOnly(3, 0), new DateTimeOffset(2026, 12, 11, 0, 30, 0, TimeSpan.Zero), Sofia)
            .Should().Be(new DateTimeOffset(2026, 12, 11, 1, 0, 0, TimeSpan.Zero));

    // A run that just finished at its own time is next due tomorrow
    [Fact]
    public void NextRun_afterTodaysTime_isTomorrowOnTheMachinesClock() =>
        BackupStatusReporter.NextRun(new TimeOnly(3, 0), new DateTimeOffset(2026, 12, 11, 1, 5, 0, TimeSpan.Zero), Sofia)
            .Should().Be(new DateTimeOffset(2026, 12, 12, 1, 0, 0, TimeSpan.Zero));

    [Fact]
    public void LastDroppedChange_findsTheNewestDropAmongPostgresLines()
    {
        const string logs = """
            2026-12-11T01:00:00.000000000Z 2026-12-11 01:00:00.000 UTC [1] LOG:  checkpoint starting: time
            2026-12-11T02:10:00.123456789Z WARN: dropped WAL file '000000010000000000000042' because archive queue exceeded 1GB
            2026-12-11T02:20:00.000000000Z WARN: dropped WAL file '000000010000000000000043' because archive queue exceeded 1GB
            """;

        PgBackRestLog.LastDroppedChange(logs).Should().Be(new DateTimeOffset(2026, 12, 11, 2, 20, 0, TimeSpan.Zero));
        PgBackRestLog.LastDroppedChange("2026-12-11T01:00:00Z LOG: all fine").Should().BeNull();
    }

    // The server reads enums by name, so their order can change without breaking old files
    [Fact]
    public void Write_namesEnumsAndReadsBack()
    {
        var folder = Directory.CreateTempSubdirectory("builder-status-").FullName;

        try
        {
            var path = BackupStatusFile.PathFor(folder, "alexandria-local");
            var status = new BackupStatus
            {
                UpdatedAt = new DateTimeOffset(2026, 12, 11, 3, 12, 0, TimeSpan.Zero),
                LocalEncrypted = true,
                S3 = true,
                Copies = [new BackupStatusCopy { Repository = BackupRepository.Bucket, LastBackupAt = DateTimeOffset.UnixEpoch, Kind = BackupKind.Incremental }],
                LastRun = new BackupStatusRun { At = DateTimeOffset.UnixEpoch, Kind = BackupKind.Full, Outcome = BackupOutcome.BucketFailed },
            };

            BackupStatusFile.Write(path, status);

            File.ReadAllText(path).Should().Contain("\"repository\": \"Bucket\"").And.Contain("\"outcome\": \"BucketFailed\"");
            File.GetUnixFileMode(path).Should().HaveFlag(UnixFileMode.OtherRead);
            BackupStatusFile.Read(path).Should().BeEquivalentTo(status);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
