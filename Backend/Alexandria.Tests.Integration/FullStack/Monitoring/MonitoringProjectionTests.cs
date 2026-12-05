using System.Net;
using System.Net.Http.Json;
using Alexandria.Common.Config;
using Alexandria.Data.Context;
using Alexandria.Data.Models;
using Alexandria.Data.Models.Enumerators;
using Alexandria.Data.Models.Enumerators.Monitoring;
using Alexandria.Dto.LyricsStats;
using Alexandria.Dto.Stats;
using Alexandria.Dto.Status;
using Alexandria.Dto.StorageStats;
using Alexandria.Tests.Common.Builders;
using Alexandria.Tests.Common.Fixtures;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Alexandria.Tests.Integration.FullStack.Monitoring;

/// <summary>
/// The status history, lyrics trend and storage ranking read narrow projections, so these run
/// the real queries end to end and check the pages still get the same answers.
/// </summary>
public class MonitoringProjectionTests(AlexandriaFixture fixture) : FullStackTestBase(fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Status_history_reads_severity_and_lifetime_of_each_incident()
    {
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var yesterday = today.AddDays(-1);

        await SeedEventsAsync(
            Event(ServiceType.Lyrics, OperationalEventSeverity.Failure,
                At(yesterday, 10), At(yesterday, 16)),
            Event(ServiceType.MediaPreviews, OperationalEventSeverity.PartialFailure,
                At(today, 0).AddMinutes(1), null),
            Event(ServiceType.Api, OperationalEventSeverity.Failure,
                At(today.AddDays(-30), 10), At(today.AddDays(-30), 11)));

        var history = (await Anon.GetFromJsonAsync<List<DailyServiceStatus>>("/api/status/history?days=2", Ct))!;

        var lyrics = history.Single(s => s.ServiceType == ServiceType.Lyrics);
        lyrics.Days.Select(d => d.Status).Should().Equal(PublicServiceState.Down, PublicServiceState.Healthy);

        var previews = history.Single(s => s.ServiceType == ServiceType.MediaPreviews);
        previews.Days.Select(d => d.Status).Should().Equal(PublicServiceState.Healthy, PublicServiceState.Degraded);

        var api = history.Single(s => s.ServiceType == ServiceType.Api);
        api.Days.Should().OnlyContain(d => d.Status == PublicServiceState.Healthy);
    }

    [Fact]
    public async Task Lyrics_trend_counts_terminal_outcomes_from_the_projected_rows()
    {
        await SeedLyricsAsync("fetched.mp3", LyricsStatus.Fetched);
        await SeedLyricsAsync("failed.mp3", LyricsStatus.FetchFailed);
        await SeedLyricsAsync("no-match.mp3", LyricsStatus.NoMatch);
        await SeedLyricsAsync("pending.mp3", LyricsStatus.PendingFetch);

        using var admin = Factory.CreateAuthenticatedClient(UserId, "Admin");
        var now = DateTime.UtcNow;

        var trend = (await admin.GetFromJsonAsync<LyricsTrendResponse>(
            TrendUrl(now.AddDays(-1), now.AddHours(1), StatsBucket.Hour), Ct))!;

        trend.Points.Sum(p => p.Total).Should().Be(3);
        trend.Points.Sum(p => p.Fetched).Should().Be(1);
        trend.Points.Sum(p => p.Failed).Should().Be(1);
    }

    [Fact]
    public async Task Lyrics_trend_refuses_a_range_longer_than_a_year()
    {
        using var admin = Factory.CreateAuthenticatedClient(UserId, "Admin");
        var now = DateTime.UtcNow;

        var tooLong = await admin.GetAsync(TrendUrl(now.AddDays(-400), now, StatsBucket.Day), Ct);
        var openEnded = await admin.GetAsync(
            $"/api/admin/lyrics/trend?from={Uri.EscapeDataString(now.AddDays(-400).ToString("O"))}", Ct);
        var aYear = await admin.GetAsync(TrendUrl(now.AddDays(-365), now, StatsBucket.Day), Ct);

        tooLong.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        openEnded.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        aYear.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Storage_ranking_names_live_users_with_their_quota()
    {
        var otherId = Guid.NewGuid();
        var deletedId = Guid.NewGuid();

        await SeedUserAsync(otherId, "other-user", 9_000L, deletedAt: null);
        await SeedUserAsync(deletedId, "deleted-user", 1_000L, deletedAt: DateTime.UtcNow);
        await SetQuotaAsync(UserId, 5_000L);

        await SeedFileWithVersionAsync(configureVersion: v => v.WithSize(500));
        await SeedFileWithVersionAsync(f => f.WithOwner(otherId), v => v.WithSize(1_500));
        await SeedFileWithVersionAsync(f => f.WithOwner(deletedId), v => v.WithSize(3_000));

        using var admin = Factory.CreateAuthenticatedClient(UserId, "Admin");
        var userName = await UserNameAsync(UserId);

        var ranking = (await admin.GetFromJsonAsync<List<UserStorageRankDto>>("/api/admin/storage/users?top=10", Ct))!;

        ranking.Select(r => r.UserId).Should().Equal(otherId, UserId);
        ranking[0].UserName.Should().Be("other-user");
        ranking[0].QuotaBytes.Should().Be(9_000L);
        ranking[0].FilesSize.Should().Be(1_500L);
        ranking[1].UserName.Should().Be(userName);
        ranking[1].QuotaBytes.Should().Be(5_000L);
        ranking[1].FilesSize.Should().Be(500L);
    }

    private static DateTime At(DateOnly date, int hour) =>
        DateTime.SpecifyKind(date.ToDateTime(new TimeOnly(hour, 0)), DateTimeKind.Utc);

    private static OperationalEvent Event(ServiceType service, OperationalEventSeverity severity,
        DateTime createdAt, DateTime? resolvedAt)
    {
        var status = OperationalEventStatus.Active;
        if (resolvedAt is not null) status = OperationalEventStatus.Resolved;

        return new OperationalEvent
        {
            Id = Guid.NewGuid(),
            ServiceType = service,
            Code = OperationalEventCode.HealthcheckUnhealthy,
            Severity = severity,
            Status = status,
            MetadataJson = $"{{\"detail\":\"{new string('x', 4_000)}\"}}",
            CreatedAt = createdAt,
            ResolvedAt = resolvedAt,
            CreatedBy = SystemConfig.SystemId
        };
    }

    private static string TrendUrl(DateTime from, DateTime to, StatsBucket bucket) =>
        $"/api/admin/lyrics/trend?from={Uri.EscapeDataString(from.ToString("O"))}" +
        $"&to={Uri.EscapeDataString(to.ToString("O"))}&bucket={(int)bucket}";

    private async Task SeedEventsAsync(params OperationalEvent[] events)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AlexandriaDbContext>();

        db.OperationalEvents.AddRange(events);
        await db.SaveChangesAsync(Ct);
    }

    private async Task SeedLyricsAsync(string name, LyricsStatus status)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AlexandriaDbContext>();

        var seed = await StreamingSeedHelper.SeedStreamableFileAsync(
            db, UserId, name, DateTime.UtcNow, durationSeconds: 180, ct: Ct);

        // A finished transcode that never started reads as a copy, so stamp the start a real run has
        var job = await db.TranspilationJobs.Where(t => t.Id == seed.JobId).Select(t => t.Job).SingleAsync(Ct);
        job.StartedAt = DateTime.UtcNow.AddMinutes(-5);
        await db.SaveChangesAsync(Ct);

        await StreamingSeedHelper.SeedLyricsAsync(db, UserId, seed.JobId, new string('l', 4_000),
            status: status, ct: Ct);
    }

    private async Task SeedUserAsync(Guid id, string userName, long quota, DateTime? deletedAt)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AlexandriaDbContext>();

        var user = new UserBuilder().WithId(id).WithUserName(userName).WithDeletedAt(deletedAt).Build();
        user.StorageQuota = quota;

        db.Users.Add(user);
        await db.SaveChangesAsync(Ct);
    }

    private async Task SetQuotaAsync(Guid id, long quota)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AlexandriaDbContext>();

        await db.Users.Where(u => u.Id == id)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.StorageQuota, quota), Ct);
    }

    private async Task<string?> UserNameAsync(Guid id)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AlexandriaDbContext>();

        return await db.Users.Where(u => u.Id == id).Select(u => u.UserName).SingleAsync(Ct);
    }
}
