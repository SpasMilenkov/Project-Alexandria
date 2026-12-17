using Alexandria.Data.Models;
using Alexandria.Data.Models.Enumerators;
using Alexandria.Repositories;
using Alexandria.Tests.Common.Builders;
using Alexandria.Tests.Common.Fixtures;
using AwesomeAssertions;
using Xunit;

namespace Alexandria.Tests.Integration.Storage;

/// <summary>
/// Whether a waiting batch counts as stalled is decided inside the SQL query, by looking at the
/// other batches of its backbone.
/// </summary>
[Collection("Database")]
public class StalledEssentiaBatchTests(DatabaseFixture fixture) : IAsyncLifetime
{
    private static readonly DateTime Cutoff = new(2026, 12, 16, 12, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        await fixture.ResetAsync();
    }

    [Fact]
    public async Task GetStalled_backboneStillCompletingBatches_returnsNothing()
    {
        await SeedAsync(Waiting(EssentiaBackbone.Effnet), Completed(EssentiaBackbone.Effnet, Cutoff.AddSeconds(30)));

        (await GetStalledIdsAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task GetStalled_lastCompletionBeforeCutoff_returnsTheOverdueBatchOnly()
    {
        var overdue = Waiting(EssentiaBackbone.Effnet);
        var recent = new EssentiaBatchBuilder().WithDispatchedAt(Cutoff.AddSeconds(10)).Build();
        await SeedAsync(overdue, recent, Completed(EssentiaBackbone.Effnet, Cutoff.AddSeconds(-30)));

        (await GetStalledIdsAsync()).Should().Equal(overdue.Id);
    }

    [Fact]
    public async Task GetStalled_onlyAnotherBackboneCompletes_returnsTheOverdueBatch()
    {
        var overdue = Waiting(EssentiaBackbone.Effnet);
        await SeedAsync(overdue, Completed(EssentiaBackbone.Maest, Cutoff.AddSeconds(30)));

        (await GetStalledIdsAsync()).Should().Equal(overdue.Id);
    }

    [Fact]
    public async Task GetStalled_recentlyTimedOutBatch_doesNotCountAsProgress()
    {
        var overdue = Waiting(EssentiaBackbone.Effnet);
        var timedOut = new EssentiaBatchBuilder()
            .WithStatus(EssentiaBatchStatus.TimedOut)
            .WithDispatchedAt(Cutoff.AddMinutes(-5))
            .WithCompletedAt(Cutoff.AddSeconds(30))
            .Build();
        await SeedAsync(overdue, timedOut);

        (await GetStalledIdsAsync()).Should().Equal(overdue.Id);
    }

    private static EssentiaBatch Waiting(EssentiaBackbone backbone) =>
        new EssentiaBatchBuilder()
            .WithBackbone(backbone)
            .WithDispatchedAt(Cutoff.AddMinutes(-5))
            .Build();

    private static EssentiaBatch Completed(EssentiaBackbone backbone, DateTime completedAt) =>
        new EssentiaBatchBuilder()
            .WithBackbone(backbone)
            .WithStatus(EssentiaBatchStatus.Completed)
            .WithDispatchedAt(Cutoff.AddMinutes(-5))
            .WithCompletedAt(completedAt)
            .Build();

    private async Task SeedAsync(params EssentiaBatch[] batches)
    {
        await using var db = fixture.CreateDbContext();
        db.EssentiaBatches.AddRange(batches);
        await db.SaveChangesAsync(Ct);
    }

    private async Task<List<Guid>> GetStalledIdsAsync()
    {
        await using var db = fixture.CreateDbContext();
        var stalled = await new EssentiaBatchRepository(db).GetStalledAsync(Cutoff, Ct);
        return stalled.Select(b => b.Id).ToList();
    }
}
