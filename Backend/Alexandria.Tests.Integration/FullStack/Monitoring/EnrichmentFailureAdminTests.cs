using System.Net;
using System.Net.Http.Json;
using Alexandria.Common.Policies;
using Alexandria.Data.Context;
using Alexandria.Data.Models;
using Alexandria.Data.Models.Enumerators;
using Alexandria.Dto.Enrichment;
using Alexandria.Tests.Common.Builders;
using Alexandria.Tests.Common.Fixtures;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Alexandria.Tests.Integration.FullStack.Monitoring;

/// <summary>
/// The admin list of files whose audio analysis is failed, and requeueing from it, through the real
/// endpoints and database.
/// </summary>
public class EnrichmentFailureAdminTests(AlexandriaFixture fixture) : FullStackTestBase(fixture)
{
    private const string FailuresRoute = "/api/admin/enrichment/failures";

    private static readonly DateTime Day = DateTime.UtcNow.Date.AddDays(-3).AddHours(12);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Failures_require_admin()
    {
        var response = await Auth.GetAsync(FailuresRoute, Ct);

        response.StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Failures_list_each_file_still_failed_once_without_its_name()
    {
        var admin = Factory.CreateAuthenticatedClient(UserId, "Admin");
        var (_, otherId) = await CreateOtherUserAsync();

        var own = await SeedFileWithVersionAsync(f => f.WithName("my-song.mp3"));
        var other = await SeedFileWithVersionAsync(f => f.WithName("their-demo.mp3").WithOwner(otherId));
        var recovered = await SeedFileWithVersionAsync(f => f.WithName("recovered.mp3"));
        await SeedAttemptAsync(own.Id, JobStatus.Failed, Day);
        var newest = await SeedAttemptAsync(own.Id, JobStatus.Failed, Day.AddDays(1));
        await SeedAttemptAsync(other.Id, JobStatus.Failed, Day);
        await SeedAttemptAsync(recovered.Id, JobStatus.Failed, Day);
        await SeedAttemptAsync(recovered.Id, JobStatus.Ready, Day.AddDays(1));

        var response = await admin.GetAsync(FailuresRoute, Ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        response.Headers.CacheControl?.NoStore.Should().BeTrue();

        var body = await response.Content.ReadFromJsonAsync<EnrichmentFailuresResponse>(Ct);
        body!.Failures.TotalCount.Should().Be(2);
        body.Reasons.Should().Equal(new EnrichmentFailureReasonCount(EnrichmentFailureReason.TimedOut, 2));

        var ownFailure = body.Failures.Items.Single(f => f.FileId == own.Id);
        ownFailure.JobId.Should().Be(newest);
        ownFailure.FailedAttempts.Should().Be(2);

        body.Failures.Items.Should().ContainSingle(f => f.FileId == other.Id);

        var json = await response.Content.ReadAsStringAsync(Ct);
        json.Should().NotContain("my-song").And.NotContain("their-demo");
    }

    [Fact]
    public async Task Requeue_failed_leaves_files_alone_that_have_since_succeeded()
    {
        var admin = Factory.CreateAuthenticatedClient(UserId, "Admin");

        var failed = await SeedFileWithVersionAsync(f => f.WithName("failed.mp3"));
        var recovered = await SeedFileWithVersionAsync(f => f.WithName("recovered.mp3"));
        var older = await SeedAttemptAsync(failed.Id, JobStatus.Failed, Day);
        var newest = await SeedAttemptAsync(failed.Id, JobStatus.Failed, Day.AddDays(1));
        var settled = await SeedAttemptAsync(recovered.Id, JobStatus.Failed, Day);
        await SeedAttemptAsync(recovered.Id, JobStatus.Ready, Day.AddDays(1));

        var all = await admin.PostAsJsonAsync("/api/admin/jobs/requeue-failed",
            new { Type = JobType.MetadataEnrichment }, Ct);
        var single = await admin.PostAsync($"/api/admin/jobs/{settled}/requeue", null, Ct);

        all.StatusCode.Should().Be(HttpStatusCode.OK);
        single.StatusCode.Should().Be(HttpStatusCode.Conflict);

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AlexandriaDbContext>();
        var jobs = await db.Jobs.AsNoTracking().ToDictionaryAsync(j => j.Id, Ct);
        jobs[newest].Status.Should().Be(JobStatus.Cancelled);
        jobs[older].Status.Should().Be(JobStatus.Cancelled);
        jobs[older].CompletedAt.Should().Be(Day);
        jobs[settled].Status.Should().Be(JobStatus.Failed);

        var afterwards = await admin.GetFromJsonAsync<EnrichmentFailuresResponse>(FailuresRoute, Ct);
        afterwards!.Failures.TotalCount.Should().Be(0);
    }

    [Fact]
    public async Task Failures_leave_out_files_that_are_now_encrypted()
    {
        var admin = Factory.CreateAuthenticatedClient(UserId, "Admin");
        var encrypted = await SeedFileWithVersionAsync(configureVersion: v => v
            .WithIsEncrypted(true)
            .WithEncryptionIv(new byte[12])
            .WithEncryptionSalt(new byte[16])
            .WithIntegrityTag(new byte[16]));
        await SeedAttemptAsync(encrypted.Id, JobStatus.Failed, Day);

        var body = await admin.GetFromJsonAsync<EnrichmentFailuresResponse>(FailuresRoute, Ct);

        body!.Failures.TotalCount.Should().Be(0);
        body.NeedsRequeueCount.Should().Be(0);
    }

    private async Task<Guid> SeedAttemptAsync(Guid fileId, JobStatus status, DateTime finishedAt)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AlexandriaDbContext>();

        var job = new JobBuilder()
            .WithType(JobType.MetadataEnrichment)
            .WithUser(UserId)
            .WithStatus(status)
            .WithError(status == JobStatus.Failed ? EnrichmentErrors.BatchTimedOut : null)
            .WithCreatedAt(finishedAt.AddMinutes(-3))
            .WithCompletedAt(finishedAt)
            .Build();
        var batch = new EssentiaBatchBuilder()
            .WithStatus(EssentiaBatchStatus.Completed)
            .WithCompletedAt(finishedAt)
            .Build();
        EssentiaBatchFile attempt = new EssentiaBatchFileBuilder()
            .WithBatch(batch.Id)
            .WithJob(job)
            .WithFile(fileId)
            .WithCreatedAt(finishedAt.AddMinutes(-3))
            .Build();

        db.EssentiaBatches.Add(batch);
        db.EssentiaBatchFiles.Add(attempt);
        await db.SaveChangesAsync(Ct);

        return job.Id;
    }
}
