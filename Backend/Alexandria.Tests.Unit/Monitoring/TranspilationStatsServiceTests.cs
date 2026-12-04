using Alexandria.Common.Repositories;
using Alexandria.Data.Models;
using Alexandria.Data.Models.Enumerators;
using Alexandria.Dto.Stats;
using Alexandria.Dto.TranspilationStats;
using Alexandria.Services.Monitoring;
using AwesomeAssertions;
using NSubstitute;

namespace Alexandria.Tests.Unit.Monitoring;

public class TranspilationStatsServiceTests
{
    private readonly ITranspilationJobRepository _repo = Substitute.For<ITranspilationJobRepository>();
    private readonly IJobRepository _jobRepo = Substitute.For<IJobRepository>();
    private readonly TranspilationStatsService _sut;

    public TranspilationStatsServiceTests()
    {
        _sut = new TranspilationStatsService(_repo, _jobRepo);
    }

    private static DateTime Utc(int year, int month, int day, int hour = 0, int minute = 0) =>
        new(year, month, day, hour, minute, 0, DateTimeKind.Utc);

    private static TranspilationJob CreateTranspilationJob(
        JobStatus status,
        DateTime createdAt,
        DateTime? startedAt = null,
        DateTime? completedAt = null)
    {
        var job = new Job
        {
            Id = Guid.NewGuid(),
            Status = status,
            StartedAt = startedAt,
            CompletedAt = completedAt,
            Type = JobType.Transpilation,
            UserId = Guid.NewGuid()
        };

        return new TranspilationJob
        {
            Id = Guid.NewGuid(),
            JobId = job.Id,
            Job = job,
            VersionId = Guid.NewGuid(),
            CreatedAt = createdAt,
            UserId = Guid.NewGuid()
        };
    }

    [Fact]
    public async Task trend_counts_partial_as_finished_and_buckets_volume_by_transcode_creation()
    {
        var windowFrom = Utc(2026, 8, 21, 10);
        var windowTo = Utc(2026, 8, 21, 13);
        var started = Utc(2026, 8, 21, 12, 30);

        // The inner jobs keep a default CreatedAt, so volume only lands in these hours when it
        // reads the transcode row's own timestamp
        var jobs = new List<TranspilationJob>
        {
            CreateTranspilationJob(JobStatus.Ready, Utc(2026, 8, 21, 11, 5), started, Utc(2026, 8, 21, 12, 37)),
            CreateTranspilationJob(JobStatus.Partial, Utc(2026, 8, 21, 12, 5), started, Utc(2026, 8, 21, 12, 40)),
            CreateTranspilationJob(JobStatus.Failed, Utc(2026, 8, 21, 12, 10), started, Utc(2026, 8, 21, 12, 50)),
            CreateTranspilationJob(JobStatus.Cancelled, Utc(2026, 8, 21, 12, 15), started, Utc(2026, 8, 21, 12, 55)),
        };
        _repo.GetJobsTouchingWindowAsync(windowFrom, windowTo, Arg.Any<CancellationToken>())
            .Returns(jobs);

        var result = await _sut.GetTrendAsync(windowFrom, windowTo, StatsBucket.Hour,
            TestContext.Current.CancellationToken);

        result.FailureRate.Should().Equal(new JobRatePoint(Utc(2026, 8, 21, 12), 3, 1));
        result.Volume.Should().Equal(
            new JobVolumePoint(Utc(2026, 8, 21, 11), 1),
            new JobVolumePoint(Utc(2026, 8, 21, 12), 3));
    }

    [Fact]
    public async Task overview_status_counts_pass_through()
    {
        var counts = new List<JobStatusCount>
        {
            new(JobStatus.Queued, 2),
            new(JobStatus.Processing, 1),
            new(JobStatus.Failed, 1),
        };
        _jobRepo.GetStatusCountsAsync(JobType.Transpilation, Arg.Any<CancellationToken>()).Returns(counts);
        _repo.GetJobsTouchingWindowAsync(Arg.Any<DateTime>(), Arg.Any<DateTime>(),
                Arg.Any<CancellationToken>())
            .Returns([]);

        var result = await _sut.GetOverviewAsync(30, TestContext.Current.CancellationToken);

        result.StatusCounts.Should().BeSameAs(counts);
        result.Duration.Should().BeNull();
    }
}
