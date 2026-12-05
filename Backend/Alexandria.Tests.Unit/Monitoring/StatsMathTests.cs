using Alexandria.Data.Models.Enumerators;
using Alexandria.Dto.Stats;
using Alexandria.Services.Monitoring;
using AwesomeAssertions;

namespace Alexandria.Tests.Unit.Monitoring;

public class StatsMathTests
{
    private static readonly JobStatus[] Terminal = [JobStatus.Ready, JobStatus.Partial, JobStatus.Failed];

    // Wide enough for every timestamp below unless a test sets its own window
    private static readonly DateTime From = Utc(2026, 8, 1);
    private static readonly DateTime To = Utc(2026, 9, 1);

    private static DateTime Utc(int year, int month, int day, int hour = 0, int minute = 0) =>
        new(year, month, day, hour, minute, 0, DateTimeKind.Utc);

    private static JobTimingRow Job(
        JobStatus status,
        DateTime? startedAt = null,
        DateTime? completedAt = null,
        DateTime? createdAt = null) =>
        new(status, createdAt ?? startedAt ?? From, startedAt, completedAt);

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
        var jobs = new List<JobTimingRow>
        {
            Job(JobStatus.Ready, Utc(2026, 8, 21, 12, 10), Utc(2026, 8, 21, 12, 37)),
            Job(JobStatus.Failed, Utc(2026, 8, 21, 11), Utc(2026, 8, 21, 11, 30)),
        };

        var points = StatsMath.FailureRate(jobs, Terminal, From, To, StatsBucket.Hour);

        points.Should().Equal(
            new JobRatePoint(Utc(2026, 8, 21, 11), 1, 1),
            new JobRatePoint(Utc(2026, 8, 21, 12), 1, 0));
    }

    [Fact]
    public void FailureRate_uses_the_completion_day_not_the_start_day()
    {
        var jobs = new List<JobTimingRow>
        {
            Job(JobStatus.Ready, Utc(2026, 8, 20, 23), Utc(2026, 8, 21, 1)),
        };

        var points = StatsMath.FailureRate(jobs, Terminal, From, To, StatsBucket.Day);

        points.Select(p => p.BucketStart).Should().Equal(Utc(2026, 8, 21));
    }

    [Fact]
    public void FailureRate_counts_only_terminal_jobs_with_a_completion_time()
    {
        var start = Utc(2026, 8, 21, 9);
        var end = Utc(2026, 8, 21, 10);
        var jobs = new List<JobTimingRow>
        {
            Job(JobStatus.Ready, start, end),
            Job(JobStatus.Partial, start, end),
            Job(JobStatus.Failed, start, end),
            Job(JobStatus.Cancelled, start, end),
            Job(JobStatus.Processing, start),
            Job(JobStatus.Failed, start),
        };

        var point = StatsMath.FailureRate(jobs, Terminal, From, To, StatsBucket.Day).Single();

        point.Total.Should().Be(3);
        point.Failed.Should().Be(1);
        point.FailureRate.Should().Be(33.33);
    }

    [Fact]
    public void FailureRate_leaves_out_jobs_that_finished_outside_the_window()
    {
        var from = Utc(2026, 8, 21, 10);
        var to = Utc(2026, 8, 21, 13);
        var jobs = new List<JobTimingRow>
        {
            // Created inside, finished after the window ends
            Job(JobStatus.Failed, Utc(2026, 8, 21, 12, 30), Utc(2026, 8, 21, 13, 5)),
            // Finished exactly when the window ends, which is outside a half-open window
            Job(JobStatus.Failed, Utc(2026, 8, 21, 12), to),
            Job(JobStatus.Ready, Utc(2026, 8, 21, 9, 20), Utc(2026, 8, 21, 10, 15)),
        };

        var points = StatsMath.FailureRate(jobs, Terminal, from, to, StatsBucket.Hour);

        points.Should().Equal(new JobRatePoint(Utc(2026, 8, 21, 10), 1, 0));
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

        var points = StatsMath.Volume(createdAt, From, To, StatsBucket.Hour);

        points.Should().Equal(
            new JobVolumePoint(Utc(2026, 8, 21, 11), 1),
            new JobVolumePoint(Utc(2026, 8, 21, 12), 2));
    }

    [Fact]
    public void Volume_leaves_out_items_created_outside_the_window()
    {
        var from = Utc(2026, 8, 21, 10);
        var to = Utc(2026, 8, 21, 13);

        // A job that started before the window but finished inside it still comes back from the
        // repository, for the failure rate
        var createdAt = new List<DateTime> { Utc(2026, 8, 21, 9, 20), from, Utc(2026, 8, 21, 12, 59), to };

        var points = StatsMath.Volume(createdAt, from, to, StatsBucket.Hour);

        points.Should().Equal(
            new JobVolumePoint(Utc(2026, 8, 21, 10), 1),
            new JobVolumePoint(Utc(2026, 8, 21, 12), 1));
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
        var jobs = new List<JobTimingRow>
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
        var jobs = new List<JobTimingRow> { Job(JobStatus.Queued) };

        StatsMath.Duration(jobs, Terminal).Should().BeNull();
    }
}
