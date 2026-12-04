using Alexandria.Data.Models;
using Alexandria.Data.Models.Enumerators;
using Alexandria.Dto.Stats;
using Alexandria.Services.Monitoring;
using AwesomeAssertions;

namespace Alexandria.Tests.Unit.Monitoring;

public class StatsMathTests
{
    private static readonly JobStatus[] Terminal = [JobStatus.Ready, JobStatus.Partial, JobStatus.Failed];

    private static DateTime Utc(int year, int month, int day, int hour = 0, int minute = 0) =>
        new(year, month, day, hour, minute, 0, DateTimeKind.Utc);

    private static Job Job(
        JobStatus status,
        DateTime? startedAt = null,
        DateTime? completedAt = null) =>
        new()
        {
            Id = Guid.NewGuid(),
            Status = status,
            Type = JobType.Transpilation,
            UserId = Guid.NewGuid(),
            StartedAt = startedAt,
            CompletedAt = completedAt,
        };

    [Fact]
    public void BucketStart_hour_drops_minutes_and_seconds_and_stays_utc()
    {
        var bucket = StatsMath.BucketStart(new DateTime(2026, 8, 21, 12, 37, 45, DateTimeKind.Utc),
            StatsBucket.Hour);

        bucket.Should().Be(Utc(2026, 8, 21, 12));
        bucket.Kind.Should().Be(DateTimeKind.Utc);
    }

    [Fact]
    public void BucketStart_day_drops_the_time_of_day()
    {
        StatsMath.BucketStart(Utc(2026, 8, 21, 23, 59), StatsBucket.Day).Should().Be(Utc(2026, 8, 21));
    }

    [Fact]
    public void FailureRate_buckets_by_completion_hour_in_order()
    {
        var jobs = new List<Job>
        {
            Job(JobStatus.Ready, Utc(2026, 8, 21, 12, 10), Utc(2026, 8, 21, 12, 37)),
            Job(JobStatus.Failed, Utc(2026, 8, 21, 11), Utc(2026, 8, 21, 11, 30)),
        };

        var points = StatsMath.FailureRate(jobs, Terminal, StatsBucket.Hour);

        points.Should().Equal(
            new JobRatePoint(Utc(2026, 8, 21, 11), 1, 1),
            new JobRatePoint(Utc(2026, 8, 21, 12), 1, 0));
    }

    [Fact]
    public void FailureRate_uses_the_completion_day_not_the_start_day()
    {
        var jobs = new List<Job>
        {
            Job(JobStatus.Ready, Utc(2026, 8, 20, 23), Utc(2026, 8, 21, 1)),
        };

        var points = StatsMath.FailureRate(jobs, Terminal, StatsBucket.Day);

        points.Select(p => p.BucketStart).Should().Equal(Utc(2026, 8, 21));
    }

    [Fact]
    public void FailureRate_counts_only_terminal_jobs_with_a_completion_time()
    {
        var start = Utc(2026, 8, 21, 9);
        var end = Utc(2026, 8, 21, 10);
        var jobs = new List<Job>
        {
            Job(JobStatus.Ready, start, end),
            Job(JobStatus.Partial, start, end),
            Job(JobStatus.Failed, start, end),
            Job(JobStatus.Cancelled, start, end),
            Job(JobStatus.Processing, start),
            Job(JobStatus.Failed, start),
        };

        var point = StatsMath.FailureRate(jobs, Terminal, StatsBucket.Day).Single();

        point.Total.Should().Be(3);
        point.Failed.Should().Be(1);
        point.FailureRate.Should().Be(33.33);
    }

    [Fact]
    public void Volume_counts_every_item_by_creation_bucket_in_order()
    {
        var createdAt = new List<DateTime>
        {
            Utc(2026, 8, 21, 12, 52),
            Utc(2026, 8, 21, 11),
            Utc(2026, 8, 21, 12, 5),
        };

        var points = StatsMath.Volume(createdAt, StatsBucket.Hour);

        points.Should().Equal(
            new JobVolumePoint(Utc(2026, 8, 21, 11), 1),
            new JobVolumePoint(Utc(2026, 8, 21, 12), 2));
    }

    [Fact]
    public void Duration_takes_the_average_and_nearest_rank_percentiles()
    {
        // Run times of 10, 20, 30, 40 and 50 minutes
        var start = Utc(2026, 8, 21, 8);
        var jobs = Enumerable.Range(1, 5)
            .Select(i => Job(JobStatus.Ready, start, start.AddMinutes(i * 10)))
            .ToList();

        var duration = StatsMath.Duration(jobs, Terminal);

        duration.Should().Be(new JobDurationStats(
            AvgMinutes: 30,
            P50Minutes: 30,
            P90Minutes: 50,
            SampleCount: 5));
    }

    [Fact]
    public void Duration_skips_unfinished_unstarted_cancelled_and_backwards_runs()
    {
        var start = Utc(2026, 8, 21, 8);
        var jobs = new List<Job>
        {
            Job(JobStatus.Ready, start, start.AddMinutes(10)),
            Job(JobStatus.Ready, completedAt: start.AddMinutes(20)),
            Job(JobStatus.Processing, start),
            Job(JobStatus.Cancelled, start, start.AddMinutes(60)),
            // Clock skew between workers can put completion before start
            Job(JobStatus.Failed, start, start.AddMinutes(-5)),
        };

        var duration = StatsMath.Duration(jobs, Terminal);

        duration!.SampleCount.Should().Be(1);
        duration.AvgMinutes.Should().Be(10);
    }

    [Fact]
    public void Duration_is_null_without_a_finished_sample()
    {
        var jobs = new List<Job> { Job(JobStatus.Queued) };

        StatsMath.Duration(jobs, Terminal).Should().BeNull();
    }
}
