using Alexandria.Common.Backups;
using Alexandria.Dto.Backups;
using Alexandria.Services.Monitoring.Backups;
using AwesomeAssertions;

namespace Alexandria.Tests.Unit.Monitoring.Backups;

public sealed class BackupHealthRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset LastNight = new(2026, 12, 11, 3, 10, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Tomorrow = new(2026, 12, 12, 3, 0, 0, TimeSpan.Zero);

    private static readonly DatabaseArchiving Archiving = new() { Enabled = true, LastArchivedAt = Now.AddMinutes(-1) };

    [Fact]
    public void Evaluate_freshBackupsOnSchedule_isHealthy()
    {
        var status = BackupHealthRules.Evaluate(Read(Report()), Archiving, Now);

        status.Health.Should().Be(BackupHealth.Healthy);
        status.LastGoodBackupAt.Should().Be(LastNight);
        status.NextBackupAt.Should().Be(Tomorrow);
    }

    [Fact]
    public void Evaluate_noReportAndArchivingOff_isNotSetUp() =>
        BackupHealthRules.Evaluate(new BackupStatusReading { Configured = true }, new DatabaseArchiving { Enabled = false }, Now)
            .Health.Should().Be(BackupHealth.NotSetUp);

    // Archiving on means backups were set up, so a missing report must not read as "not set up"
    [Fact]
    public void Evaluate_noReportButArchivingOn_isUnknown() =>
        BackupHealthRules.Evaluate(new BackupStatusReading { Configured = false }, Archiving, Now).Health.Should().Be(BackupHealth.Unknown);

    [Fact]
    public void Evaluate_unreadableReport_isUnknownNeverHealthy() =>
        BackupHealthRules.Evaluate(new BackupStatusReading { Configured = true, Unreadable = true, Report = Report() }, Archiving, Now)
            .Health.Should().Be(BackupHealth.Unknown);

    // A stack started from a Compose file without the backup container keeps archiving on and fails every attempt
    [Fact]
    public void Evaluate_archivingFailing_beatsEverythingElse()
    {
        var failing = Archiving with { LastFailedAt = Now };
        var report = Report() with { LastRun = new BackupStatusReportRun { At = LastNight, Outcome = BackupRunOutcome.Failed } };

        var status = BackupHealthRules.Evaluate(Read(report), failing, Now);

        status.Health.Should().Be(BackupHealth.ChangesNotArchived);
        status.ArchivingFailedAt.Should().Be(Now);
    }

    [Fact]
    public void Evaluate_archivingRecovered_isNotFailing() =>
        BackupHealthRules.Evaluate(Read(Report()), Archiving with { LastFailedAt = Now.AddHours(-2) }, Now)
            .Should().Match<BackupStatusDto>(status => status.Health == BackupHealth.Healthy && status.ArchivingFailedAt == null);

    [Fact]
    public void Evaluate_archivingTurnedOffAfterSetup_isChangesNotArchived() =>
        BackupHealthRules.Evaluate(Read(Report()), new DatabaseArchiving { Enabled = false }, Now).Health.Should().Be(BackupHealth.ChangesNotArchived);

    [Theory]
    [InlineData(BackupRunOutcome.Failed)]
    [InlineData(BackupRunOutcome.StackStopped)]
    [InlineData(BackupRunOutcome.BucketFailed)]
    public void Evaluate_lastRunFailed_isLastBackupFailed(BackupRunOutcome outcome) =>
        BackupHealthRules.Evaluate(Read(Report() with { LastRun = new BackupStatusReportRun { At = LastNight, Outcome = outcome } }), Archiving, Now)
            .Health.Should().Be(BackupHealth.LastBackupFailed);

    // Backups that may not restore matter more than a gap in some of them
    [Fact]
    public void Evaluate_testRestoreFailed_beatsARecoveryGap() =>
        BackupHealthRules.Evaluate(Read(Report() with { TestRestoreFailedAt = LastNight, ChangesDroppedAt = LastNight.AddHours(2) }), Archiving, Now)
            .Health.Should().Be(BackupHealth.TestRestoreFailed);

    [Fact]
    public void Evaluate_changesDroppedSinceTheLastBackup_isRecoveryGap() =>
        BackupHealthRules.Evaluate(Read(Report() with { ChangesDroppedAt = LastNight.AddHours(2) }), Archiving, Now)
            .Health.Should().Be(BackupHealth.RecoveryGap);

    // A backup after the drop starts a new unbroken range
    [Fact]
    public void Evaluate_changesDroppedBeforeTheLastBackup_isHealthy() =>
        BackupHealthRules.Evaluate(Read(Report() with { ChangesDroppedAt = LastNight.AddHours(-2) }), Archiving, Now)
            .Health.Should().Be(BackupHealth.Healthy);

    [Fact]
    public void Evaluate_noSchedule_isNotScheduled() =>
        BackupHealthRules.Evaluate(Read(Report() with { Schedule = null }), Archiving, Now).Health.Should().Be(BackupHealth.NotScheduled);

    // A timer that stopped never reports, so the missed run itself is the signal
    [Fact]
    public void Evaluate_scheduledRunMissedPastTheGrace_isOverdue()
    {
        var missed = Report() with { Schedule = new BackupStatusReportSchedule { Time = "03:00", NextRunAt = LastNight.AddHours(-1) } };

        BackupHealthRules.Evaluate(Read(missed), Archiving, LastNight.AddHours(-1) + BackupHealthRules.OverdueAfter + TimeSpan.FromMinutes(1))
            .Health.Should().Be(BackupHealth.Overdue);
        BackupHealthRules.Evaluate(Read(missed), Archiving, LastNight.AddHours(-1) + BackupHealthRules.OverdueAfter - TimeSpan.FromMinutes(1))
            .Health.Should().Be(BackupHealth.Healthy);
    }

    // The S3 copy failing quietly every night must not hide behind a fresh folder copy
    [Fact]
    public void Evaluate_oneCopyStale_reportsTheOldestCopy()
    {
        var report = Report() with
        {
            Copies =
            [
                new BackupStatusReportCopy { Repository = "Folder", LastBackupAt = LastNight },
                new BackupStatusReportCopy { Repository = "Bucket", LastBackupAt = LastNight.AddDays(-3) },
            ],
        };

        BackupHealthRules.Evaluate(Read(report), Archiving, Now).LastGoodBackupAt.Should().Be(LastNight.AddDays(-3));
    }

    [Fact]
    public void Evaluate_copyWithoutAnyBackup_isOverdue() =>
        BackupHealthRules.Evaluate(Read(Report() with { Copies = [new BackupStatusReportCopy { Repository = "Folder" }] }), Archiving, Now)
            .Health.Should().Be(BackupHealth.Overdue);

    private static BackupStatusReading Read(BackupStatusReport report) => new() { Configured = true, Report = report };

    private static BackupStatusReport Report() => new()
    {
        Version = BackupStatusReport.SupportedVersion,
        UpdatedAt = LastNight,
        LocalEncrypted = true,
        S3 = false,
        Copies = [new BackupStatusReportCopy { Repository = "Folder", LastBackupAt = LastNight }],
        Schedule = new BackupStatusReportSchedule { Time = "03:00", NextRunAt = Tomorrow },
        LastRun = new BackupStatusReportRun { At = LastNight.AddMinutes(-10), Outcome = BackupRunOutcome.Succeeded },
    };
}
