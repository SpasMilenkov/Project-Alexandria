using Alexandria.Common.Backups;
using Alexandria.Common.Config;
using Alexandria.Common.Services;
using Alexandria.Dto.Backups;
using Alexandria.Services.Monitoring.Backups;
using AwesomeAssertions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NSubstitute;

namespace Alexandria.Tests.Unit.Monitoring.Backups;

public sealed class BackupStatusServiceTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("backup-status-").FullName;
    private readonly IDatabaseArchivingProbe _archiving = Substitute.For<IDatabaseArchivingProbe>();

    public BackupStatusServiceTests()
    {
        _archiving.ReadAsync(Arg.Any<CancellationToken>()).Returns(new DatabaseArchiving { Enabled = true, LastArchivedAt = DateTimeOffset.UtcNow });
    }

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    // The exact text the Builder writes, so a change on either side shows here
    [Fact]
    public async Task GetAsync_builderFile_isReadWithEnumsByName()
    {
        await File.WriteAllTextAsync(Path.Combine(_folder, "alexandria-local.json"), """
            {
              "version": 1,
              "updatedAt": "2026-12-11T03:12:00+00:00",
              "localEncrypted": false,
              "s3": true,
              "copies": [
                { "repository": "Folder", "lastBackupAt": "2026-12-11T03:05:00+00:00", "kind": "Incremental" },
                { "repository": "Bucket", "lastBackupAt": "2026-12-11T03:11:00+00:00", "kind": "Incremental" }
              ],
              "schedule": { "time": "03:00", "nextRunAt": "2099-12-12T02:00:00+00:00" },
              "lastRun": { "at": "2026-12-11T03:00:00+00:00", "kind": "Incremental", "outcome": "BucketFailed", "automatic": true },
              "changesDroppedAt": null,
              "lastTestRestoreAt": null
            }
            """, TestContext.Current.CancellationToken);

        var status = await CreateSut("alexandria-local.json").GetAsync(TestContext.Current.CancellationToken);

        status.Health.Should().Be(BackupHealth.LastBackupFailed);
        status.LastRunOutcome.Should().Be(BackupRunOutcome.BucketFailed);
        status.LastGoodBackupAt.Should().Be(new DateTimeOffset(2026, 12, 11, 3, 5, 0, TimeSpan.Zero));
        status.ScheduledTime.Should().Be("03:00");
        status.S3Copy.Should().BeTrue();
        status.LocalEncrypted.Should().BeFalse();
    }

    [Fact]
    public async Task GetAsync_noSetting_saysTheReportIsNotConfigured()
    {
        var status = await CreateSut(null).GetAsync(TestContext.Current.CancellationToken);

        status.ReportConfigured.Should().BeFalse();
        status.Health.Should().Be(BackupHealth.Unknown);
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("""{ "version": 2, "updatedAt": "2026-12-11T03:12:00+00:00" }""")]
    public async Task GetAsync_unreadableOrNewerFile_isUnknown(string content)
    {
        await File.WriteAllTextAsync(Path.Combine(_folder, "status.json"), content, TestContext.Current.CancellationToken);

        (await CreateSut("status.json").GetAsync(TestContext.Current.CancellationToken)).Health.Should().Be(BackupHealth.Unknown);
    }

    [Fact]
    public async Task GetAsync_missingFileWithArchivingOff_isNotSetUp()
    {
        _archiving.ReadAsync(Arg.Any<CancellationToken>()).Returns(new DatabaseArchiving { Enabled = false });

        (await CreateSut("missing.json").GetAsync(TestContext.Current.CancellationToken)).Health.Should().Be(BackupHealth.NotSetUp);
    }

    private BackupStatusService CreateSut(string? relativeFile)
    {
        var environment = Substitute.For<IHostEnvironment>();
        environment.ContentRootPath.Returns(_folder);

        return new BackupStatusService(_archiving, Options.Create(new BackupStatusConfig { StatusFile = relativeFile }), environment,
            TimeProvider.System, NullLogger<BackupStatusService>.Instance);
    }
}
