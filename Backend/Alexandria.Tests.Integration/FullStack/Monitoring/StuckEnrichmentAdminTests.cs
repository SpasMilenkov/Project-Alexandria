using System.Net.Http.Json;
using Alexandria.Data.Context;
using Alexandria.Data.Models.Enumerators;
using Alexandria.Dto.Enrichment;
using Alexandria.Tests.Common.Builders;
using Alexandria.Tests.Common.Fixtures;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Alexandria.Tests.Integration.FullStack.Monitoring;

/// <summary>
/// The admin list of stuck files, which has to tell a hung model from one working through a queue.
/// </summary>
public class StuckEnrichmentAdminTests(AlexandriaFixture fixture) : FullStackTestBase(fixture)
{
    private const string StuckRoute = "/api/admin/enrichment/stuck";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Waiting_files_are_stuck_only_while_the_model_completes_nothing()
    {
        var admin = Factory.CreateAuthenticatedClient(UserId, "Admin");
        var waiting = await SeedFileWithVersionAsync();
        var dispatchedAt = DateTime.UtcNow.AddHours(-1);

        var job = new JobBuilder()
            .WithType(JobType.MetadataEnrichment)
            .WithUser(UserId)
            .WithStatus(JobStatus.Queued)
            .WithCreatedAt(dispatchedAt)
            .Build();
        var batch = new EssentiaBatchBuilder()
            .WithStatus(EssentiaBatchStatus.Dispatched)
            .WithDispatchedAt(dispatchedAt)
            .Build();
        var attempt = new EssentiaBatchFileBuilder()
            .WithBatch(batch.Id)
            .WithJob(job)
            .WithFile(waiting.Id)
            .WithCreatedAt(dispatchedAt)
            .Build();
        await SaveAsync(batch, attempt);

        var idle = await admin.GetFromJsonAsync<List<EnrichmentStuckDto>>(StuckRoute, Ct);

        await SaveAsync(new EssentiaBatchBuilder()
            .WithStatus(EssentiaBatchStatus.Completed)
            .WithCompletedAt(DateTime.UtcNow.AddMinutes(-5))
            .Build());
        var working = await admin.GetFromJsonAsync<List<EnrichmentStuckDto>>(StuckRoute, Ct);

        idle.Should().ContainSingle().Which.FileId.Should().Be(waiting.Id);
        working.Should().BeEmpty();
    }

    private async Task SaveAsync(params object[] entities)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AlexandriaDbContext>();
        db.AddRange(entities);
        await db.SaveChangesAsync(Ct);
    }
}
