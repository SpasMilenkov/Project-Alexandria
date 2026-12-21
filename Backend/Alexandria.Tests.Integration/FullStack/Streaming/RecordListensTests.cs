using System.Net;
using System.Net.Http.Json;
using Alexandria.Data.Models;
using Alexandria.Dto.Files.Streaming;
using Alexandria.Tests.Common.Builders;
using Alexandria.Tests.Common.Fixtures;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace Alexandria.Tests.Integration.FullStack.Streaming;

public class RecordListensTests(AlexandriaFixture fixture) : FullStackTestBase(fixture)
{
    private const string Route = "/api/stream-history/listens";

    private static DateTime Noon => DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-2)
        .ToDateTime(new TimeOnly(12, 0), DateTimeKind.Utc);

    private async Task<Guid> SeedFileAsync(string name)
    {
        await using var db = Fixture.CreateDbContext();
        var seed = await StreamingSeedHelper.SeedStreamableFileAsync(
            db, UserId, name, Noon, 600, ct: TestContext.Current.CancellationToken);

        return seed.FileId;
    }

    private static FinishedListen Listen(Guid fileId, DateTime endedAt, long listened, bool finished = false) => new()
    {
        Id = Guid.NewGuid(), FileId = fileId, StartedAt = endedAt.AddSeconds(-listened), EndedAt = endedAt,
        EndPositionSeconds = listened, ListenedSeconds = listened, PlaybackFinished = finished,
    };

    private Task<HttpResponseMessage> SendAsync(params FinishedListen[] listens) =>
        Auth.PostAsJsonAsync(Route, new { Listens = listens }, TestContext.Current.CancellationToken);

    private async Task<StreamHistory> HistoryAsync(Guid fileId)
    {
        await using var db = Fixture.CreateDbContext();

        return await db.StreamHistories.AsNoTracking().Include(h => h.Sessions)
            .SingleAsync(h => h.FileId == fileId && h.UserId == UserId, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task RecordListens_out_of_order_keeps_every_listen_and_the_latest_position()
    {
        var fileId = await SeedFileAsync("offline.mp3");
        var later = Listen(fileId, Noon.AddHours(3), 600, finished: true);
        var earlier = Listen(fileId, Noon, 40);

        var response = await SendAsync(later, earlier);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        var history = await HistoryAsync(fileId);
        history.TotalListenedSeconds.Should().Be(640);
        history.QualifiedPlayCount.Should().Be(2);
        history.HasFinished.Should().BeTrue();
        history.PositionSeconds.Should().Be(600);
        history.LastPlayedAt.Should().Be(Noon.AddHours(3));
        history.LastAccessedAt.Should().Be(Noon.AddHours(3));
        history.Sessions.Single(s => s.Id == earlier.Id).StartedAt.Should().Be(Noon.AddSeconds(-40));
    }

    [Fact]
    public async Task RecordListens_sent_twice_at_once_counts_each_listen_once()
    {
        var fileId = await SeedFileAsync("twice.mp3");
        var listens = new[] { Listen(fileId, Noon, 40), Listen(fileId, Noon.AddHours(1), 50) };

        var responses = await Task.WhenAll(SendAsync(listens), SendAsync(listens), SendAsync(listens));

        responses.Should().OnlyContain(r => r.StatusCode == HttpStatusCode.NoContent);
        var history = await HistoryAsync(fileId);
        history.TotalListenedSeconds.Should().Be(90);
        history.QualifiedPlayCount.Should().Be(2);
        history.Sessions.Should().HaveCount(2);
    }

    [Fact]
    public async Task RecordListens_files_the_user_does_not_have_do_not_stop_the_rest()
    {
        var ct = TestContext.Current.CancellationToken;
        var mine = await SeedFileAsync("mine.mp3");
        var trashed = await SeedFileAsync("trashed.mp3");
        Guid foreign;

        await using (var db = Fixture.CreateDbContext())
        {
            await db.Files.Where(f => f.Id == trashed)
                .ExecuteUpdateAsync(s => s.SetProperty(f => f.DeletedAt, DateTime.UtcNow), ct);

            var other = new UserBuilder().Build();
            db.Users.Add(other);
            await db.SaveChangesAsync(ct);
            foreign = (await StreamingSeedHelper.SeedStreamableFileAsync(
                db, other.Id, "foreign.mp3", Noon, 600, ct: ct)).FileId;
        }

        var response = await SendAsync(
            Listen(Guid.NewGuid(), Noon, 40), Listen(trashed, Noon, 40), Listen(foreign, Noon, 40),
            Listen(mine, Noon, 40));

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await HistoryAsync(mine)).QualifiedPlayCount.Should().Be(1);
        await using var verification = Fixture.CreateDbContext();
        (await verification.StreamHistories.CountAsync(ct)).Should().Be(1);
    }

    [Fact]
    public async Task RecordListens_closes_a_session_that_was_started_online()
    {
        var ct = TestContext.Current.CancellationToken;
        var fileId = await SeedFileAsync("cut-off.mp3");
        var started = await Auth.PostAsJsonAsync("/api/stream-history/sessions",
            new StartSessionRequest { FileId = fileId }, ct);
        var session = await started.Content.ReadFromJsonAsync<StreamSessionDto>(ct);
        var endedAt = DateTimeOffset.UtcNow;

        var response = await SendAsync(new FinishedListen
        {
            Id = session!.Id, FileId = fileId, StartedAt = session.StartedAt, EndedAt = endedAt,
            EndPositionSeconds = 45, ListenedSeconds = 45,
        });

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        var history = await HistoryAsync(fileId);
        history.TotalListenedSeconds.Should().Be(45);
        history.Sessions.Should().ContainSingle().Which.EndedAt.Should().NotBeNull();
    }

    [Fact]
    public async Task RecordListens_id_of_another_session_leaves_that_session_alone()
    {
        var first = await SeedFileAsync("first.mp3");
        var second = await SeedFileAsync("second.mp3");
        var original = Listen(first, Noon, 40);
        await SendAsync(original);

        var response = await SendAsync(new FinishedListen
        {
            Id = original.Id, FileId = second, StartedAt = Noon, EndedAt = Noon.AddMinutes(5),
            EndPositionSeconds = 300, ListenedSeconds = 300,
        });

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await HistoryAsync(first)).TotalListenedSeconds.Should().Be(40);
        (await HistoryAsync(second)).TotalListenedSeconds.Should().Be(0);
    }

    [Fact]
    public async Task RecordListens_ending_before_it_started_is_refused()
    {
        var fileId = await SeedFileAsync("backwards.mp3");

        var response = await SendAsync(new FinishedListen
        {
            Id = Guid.NewGuid(), FileId = fileId, StartedAt = Noon, EndedAt = Noon.AddMinutes(-1),
        });

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}
