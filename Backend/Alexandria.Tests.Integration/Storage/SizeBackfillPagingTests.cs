using Alexandria.Data.Models;
using Alexandria.Data.Models.Enumerators;
using Alexandria.Repositories;
using Alexandria.Tests.Common.Builders;
using Alexandria.Tests.Common.Fixtures;
using AwesomeAssertions;
using Xunit;

namespace Alexandria.Tests.Integration.Storage;

/// <summary>
/// The size backfills page with a Guid keyset cursor, and representations page by job through
/// a distinct subquery. Both translations only show up against a real database.
/// </summary>
[Collection("Database")]
public class SizeBackfillPagingTests(DatabaseFixture fixture) : IAsyncLifetime
{
    private readonly Guid _userId = Guid.NewGuid();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await using var db = fixture.CreateDbContext();
        db.Users.Add(new UserBuilder().WithId(_userId).Build());
        await db.SaveChangesAsync(Ct);
    }

    public async ValueTask DisposeAsync()
    {
        await fixture.ResetAsync();
    }

    [Fact]
    public async Task PreviewMissingSizes_cursorWalksEveryUnsizedRowOnce()
    {
        var missing = new List<Guid>();
        for (var i = 0; i < 3; i++)
            missing.Add(await SeedPreviewAsync(size: 0));

        await SeedPreviewAsync(size: 500);

        await using var db = fixture.CreateDbContext();
        var repository = new PreviewRepository(db);

        var first = await repository.GetMissingSizesAsync(null, 2, Ct);
        var second = await repository.GetMissingSizesAsync(first[^1].Id, 2, Ct);
        var third = await repository.GetMissingSizesAsync(second[^1].Id, 2, Ct);

        first.Should().HaveCount(2);
        second.Should().ContainSingle();
        third.Should().BeEmpty();
        first.Concat(second).Select(p => p.Id).Should().BeEquivalentTo(missing);
        first.Should().AllSatisfy(p => p.Version.Should().NotBeNull());
    }

    [Fact]
    public async Task RepresentationMissingSizes_pagesWholeJobsAndSkipsSizedRows()
    {
        var jobs = new List<Guid>();
        for (var i = 0; i < 3; i++)
            jobs.Add(await SeedJobWithUnsizedLanesAsync(i, lanes: 2));

        await using var db = fixture.CreateDbContext();
        var repository = new StreamingRepresentationRepository(db);

        var first = await repository.GetMissingSizesAsync(null, 2, Ct);
        var second = await repository.GetMissingSizesAsync(first[^1].TranspilationId, 2, Ct);
        var third = await repository.GetMissingSizesAsync(second[^1].TranspilationId, 2, Ct);

        first.Should().HaveCount(4);
        first.Select(r => r.TranspilationId).Distinct().Should().HaveCount(2);
        second.Should().HaveCount(2);
        third.Should().BeEmpty();
        first.Concat(second).Select(r => r.TranspilationId).Distinct().Should().BeEquivalentTo(jobs);
        first.Concat(second).Should().AllSatisfy(r =>
        {
            r.Size.Should().Be(0);
            r.Job.SegmentPrefix.Should().NotBeNull();
        });
    }

    private async Task<Guid> SeedPreviewAsync(long size)
    {
        await using var db = fixture.CreateDbContext();

        var content = new ContentObjectBuilder().Build();
        var version = new FileVersionBuilder()
            .WithContentObject(content)
            .WithCreatedBy(_userId)
            .WithMimeType("image/png")
            .Build();
        var file = new FileBuilder()
            .WithOwner(_userId)
            .WithMimeType("image/png")
            .Build();

        version.File = file;
        db.AddRange(content, version, file);
        await db.SaveChangesAsync(Ct);

        var preview = new Preview
        {
            Id = Guid.NewGuid(),
            MimeType = "image/png",
            Size = size,
            Kind = PreviewKind.Thumbnail,
            CreatedAt = DateTime.UtcNow,
            VersionId = version.Id,
            ObjectKey = $"thumbnails/{Guid.NewGuid():N}",
        };

        db.Add(preview);
        await db.SaveChangesAsync(Ct);

        return preview.Id;
    }

    private async Task<Guid> SeedJobWithUnsizedLanesAsync(int index, int lanes)
    {
        await using var db = fixture.CreateDbContext();

        // The helper adds one lane that already has a size, which must stay out of the page.
        var seed = await StreamingSeedHelper.SeedStreamableFileAsync(
            db, _userId, $"track-{index}", DateTime.UtcNow, 180, ct: Ct);

        for (var lane = 0; lane < lanes; lane++)
        {
            db.Add(new StreamingRepresentation
            {
                Id = Guid.NewGuid(),
                TranspilationId = seed.JobId,
                Codec = StreamCodec.Opus,
                BitrateKbps = 64 * (lane + 1),
                Status = RepresentationStatus.Ready,
                Size = 0,
                CreatedAt = DateTime.UtcNow,
            });
        }

        await db.SaveChangesAsync(Ct);

        return seed.JobId;
    }
}