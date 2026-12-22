using System.Net.Http.Json;
using Alexandria.Data.Context;
using Alexandria.Data.Models.Enumerators;
using Alexandria.Dto.Files;
using Alexandria.Dto.Files.Streaming;
using Alexandria.Tests.Common.Builders;
using Alexandria.Tests.Common.Fixtures;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Alexandria.Tests.Integration.FullStack.Streaming;

public class MusicLibrarySizeTests(AlexandriaFixture fixture) : FullStackTestBase(fixture)
{
    private const string Route = "/api/streaming/library-size";

    private static readonly DateTime SeedBase = new(2026, 9, 10, 12, 0, 0, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Size_empty_library_is_zero()
    {
        var size = await Auth.GetFromJsonAsync<MusicLibrarySize>(Route, Ct);

        size.Should().Be(new MusicLibrarySize { TrackCount = 0, TotalBytes = 0 });
    }

    [Fact]
    public async Task Size_counts_the_current_versions_of_the_tracks_the_library_lists()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AlexandriaDbContext>();

        await SeedAsync(db, UserId, "kept.mp3", 1_000);
        var updated = await SeedAsync(db, UserId, "updated.mp3", 20_000);
        await AddCurrentVersionAsync(db, updated.FileId, 5_000);

        var trashed = await SeedAsync(db, UserId, "trashed.mp3", 300_000);
        await db.Files.Where(f => f.Id == trashed.FileId)
            .ExecuteUpdateAsync(s => s.SetProperty(f => f.DeletedAt, DateTime.UtcNow), Ct);

        var unplayable = await SeedAsync(db, UserId, "unplayable.mp3", 4_000_000);
        await db.StreamingRepresentations.Where(r => r.TranspilationId == unplayable.JobId)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.Status, RepresentationStatus.Failed), Ct);

        await SeedAsync(db, UserId, "video.mp4", 50_000_000, isVideo: true);

        var (_, otherUserId) = await CreateOtherUserAsync();
        await SeedAsync(db, otherUserId, "foreign.mp3", 600_000_000);

        var size = await Auth.GetFromJsonAsync<MusicLibrarySize>(Route, Ct);
        var library = await Auth.GetFromJsonAsync<PaginatedResult<MediaFileDto>>(
            "/api/streaming/files?page=1&pageSize=50&isVideo=false", Ct);

        size.Should().Be(new MusicLibrarySize { TrackCount = 2, TotalBytes = 6_000 });
        library!.TotalCount.Should().Be(size.TrackCount);
        library.Items.Sum(i => i.Size).Should().Be(size.TotalBytes);
    }

    private static async Task<StreamableFileSeed> SeedAsync(
        AlexandriaDbContext db, Guid ownerId, string name, long size, bool isVideo = false)
    {
        var seed = await StreamingSeedHelper.SeedStreamableFileAsync(
            db, ownerId, name, SeedBase, 120.0, isVideo, Ct);
        await db.FileVersions.Where(v => v.Id == seed.VersionId)
            .ExecuteUpdateAsync(s => s.SetProperty(v => v.Size, size), Ct);

        return seed;
    }

    // Not transcoded yet, so the track still plays from its first version.
    private async Task AddCurrentVersionAsync(AlexandriaDbContext db, Guid fileId, long size)
    {
        var file = await db.Files.SingleAsync(f => f.Id == fileId, Ct);
        var newer = new FileVersionBuilder()
            .WithContentObject(new ContentObjectBuilder().Build())
            .WithCreatedBy(UserId)
            .WithMimeType("audio/mpeg")
            .WithVersionNumber(2)
            .WithSize(size)
            .Build();
        newer.FileId = file.Id;
        newer.File = file;
        db.FileVersions.Add(newer);
        await db.SaveChangesAsync(Ct);

        file.CurrentVersionId = newer.Id;
        await db.SaveChangesAsync(Ct);
    }
}
