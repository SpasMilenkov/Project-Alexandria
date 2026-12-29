using Alexandria.Common.Config;
using Alexandria.Data.Context;
using Alexandria.Data.Models;
using Alexandria.Data.Models.Enumerators;
using Alexandria.Services.Storage.Cleanup;
using Alexandria.Tests.Common.Builders;
using Alexandria.Tests.Common.Fixtures;
using Amazon.S3;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;

namespace Alexandria.Tests.Integration.FullStack.Files;

/// <summary>
/// The cleanup of deleted content that playlists and share links still point to.
/// </summary>
public class CleanupLinkedContentTests(AlexandriaFixture fixture) : FullStackTestBase(fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static DateTime PastRetention => DateTime.UtcNow.AddDays(-31);

    private async Task<T> DbAsync<T>(Func<AlexandriaDbContext, Task<T>> query)
    {
        using var scope = Factory.Services.CreateScope();

        return await query(scope.ServiceProvider.GetRequiredService<AlexandriaDbContext>());
    }

    private Task<StreamableFileSeed> SeedSongAsync(string name) => DbAsync(db =>
        StreamingSeedHelper.SeedStreamableFileAsync(db, UserId, name, DateTime.UtcNow.AddDays(-60), 120, ct: Ct));

    private async Task<Guid> SeedPlaylistAsync(params Guid[] jobIds) =>
        (await DbAsync(db => StreamingSeedHelper.SeedPlaylistAsync(db, UserId, "Mix", jobIds, Ct))).PlaylistId;

    /// <summary>Gives the song a newer version and makes it the current one.</summary>
    /// <returns>The stream job of that version.</returns>
    private Task<Guid> AddCurrentVersionAsync(Guid fileId) => DbAsync(async db =>
    {
        var content = new ContentObjectBuilder().Build();
        var version = new FileVersionBuilder()
            .WithContentObject(content)
            .WithCreatedBy(UserId)
            .WithMimeType("audio/mpeg")
            .WithVersionNumber(2)
            .Build();
        version.FileId = fileId;
        db.ContentObjects.Add(content);
        db.FileVersions.Add(version);
        await db.SaveChangesAsync(Ct);
        await db.Files.Where(f => f.Id == fileId)
            .ExecuteUpdateAsync(s => s.SetProperty(f => f.CurrentVersionId, version.Id), Ct);

        var job = new JobBuilder()
            .WithStatus(JobStatus.Ready)
            .WithType(JobType.Transpilation)
            .WithUser(UserId)
            .WithCompletedAt(DateTime.UtcNow)
            .Build();
        var transcode = new TranspilationJob
        {
            Id = Guid.NewGuid(),
            VersionId = version.Id,
            JobId = job.Id,
            UserId = UserId,
            CreatedAt = DateTime.UtcNow,
        };
        db.Add(job);
        db.Add(transcode);
        await db.SaveChangesAsync(Ct);

        return transcode.Id;
    });

    /// <summary>Puts the version in the state it has once its 30 days are over.</summary>
    private Task<int> ExpireVersionAsync(Guid versionId) => DbAsync(async db =>
    {
        await db.FileVersions.Where(v => v.Id == versionId)
            .ExecuteUpdateAsync(s => s.SetProperty(v => v.DeletedAt, PastRetention), Ct);

        return await db.ContentObjects
            .Where(c => db.FileVersions.Any(v => v.Id == versionId && v.ContentObjectId == c.Id))
            .ExecuteUpdateAsync(s => s
                .SetProperty(c => c.IsPromoted, true)
                .SetProperty(c => c.OrphanedAt, PastRetention), Ct);
    });

    private async Task ExpireFileAsync(StreamableFileSeed song)
    {
        await DbAsync(db => db.Files.Where(f => f.Id == song.FileId)
            .ExecuteUpdateAsync(s => s.SetProperty(f => f.DeletedAt, PastRetention), Ct));
        await ExpireVersionAsync(song.VersionId);
    }

    private async Task CleanUpAsync()
    {
        var worker = new OrphanedCleanupWorker(
            Factory.Services,
            Factory.Services.GetRequiredService<IAmazonS3>(),
            Factory.Services.GetRequiredService<IOptions<S3Config>>(),
            Factory.Services.GetRequiredService<ILogger<OrphanedCleanupWorker>>());

        await worker.CleanupOrphanedContentAsync(Ct);
    }

    private Task<bool> VersionExistsAsync(Guid versionId) =>
        DbAsync(db => db.FileVersions.AnyAsync(v => v.Id == versionId, Ct));

    private Task<List<PlaylistItem>> ItemsAsync(Guid playlistId) => DbAsync(db => db.PlaylistItems.AsNoTracking()
        .Where(i => i.PlaylistId == playlistId).OrderBy(i => i.Position).ToListAsync(Ct));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Cleanup_ofASongInAPlaylist_removesItsEntryAndKeepsTheOthers(bool wasRemovedFromPlaylist)
    {
        var expired = await SeedSongAsync("expired.mp3");
        var kept = await SeedSongAsync("kept.mp3");
        var playlistId = await SeedPlaylistAsync(expired.JobId, kept.JobId);
        await DbAsync(async db =>
        {
            await StreamingSeedHelper.SeedLyricsAsync(db, UserId, expired.JobId, "la la la", ct: Ct);

            return await db.PlaylistItems.Where(i => wasRemovedFromPlaylist && i.TranspilationJobId == expired.JobId)
                .ExecuteUpdateAsync(s => s.SetProperty(i => i.DeletedAt, PastRetention), Ct);
        });
        await ExpireFileAsync(expired);

        await CleanUpAsync();

        (await VersionExistsAsync(expired.VersionId)).Should().BeFalse();
        (await ItemsAsync(playlistId)).Select(i => i.TranspilationJobId).Should().Equal(kept.JobId);
        (await DbAsync(db => db.Files.AnyAsync(f => f.Id == expired.FileId, Ct)))
            .Should().BeTrue("the listening history hangs on it");
    }

    [Fact]
    public async Task Cleanup_ofAnOldVersion_removesItsEntryAndKeepsTheCurrentOnes()
    {
        var song = await SeedSongAsync("song.mp3");
        var currentJobId = await AddCurrentVersionAsync(song.FileId);
        var playlistId = await SeedPlaylistAsync(song.JobId, currentJobId);
        await ExpireVersionAsync(song.VersionId);

        await CleanUpAsync();

        (await VersionExistsAsync(song.VersionId)).Should().BeFalse();
        (await ItemsAsync(playlistId)).Should().ContainSingle()
            .Which.TranspilationJobId.Should().Be(currentJobId);
    }

    [Fact]
    public async Task Cleanup_removesLinksToThatVersionAndKeepsLinksToTheFile()
    {
        var song = await SeedSongAsync("song.mp3");
        await AddCurrentVersionAsync(song.FileId);
        await DbAsync(db =>
        {
            db.AddRange(NewLink("pinned", song.FileId, song.VersionId), NewLink("current", song.FileId, null));

            return db.SaveChangesAsync(Ct);
        });
        await ExpireVersionAsync(song.VersionId);

        await CleanUpAsync();

        (await VersionExistsAsync(song.VersionId)).Should().BeFalse();
        (await DbAsync(db => db.Set<SignedUrl>().Select(s => s.Token).ToListAsync(Ct))).Should().Equal("current");
    }

    [Fact]
    public async Task Cleanup_thatFindsALiveCopy_changesNothing()
    {
        var song = await SeedSongAsync("song.mp3");
        var playlistId = await SeedPlaylistAsync(song.JobId);
        await ExpireFileAsync(song);
        var content = await DbAsync(async db =>
        {
            var expired = await db.FileVersions.AsNoTracking().Include(v => v.ContentObject)
                .SingleAsync(v => v.Id == song.VersionId, Ct);
            var copy = new FileBuilder().WithOwner(UserId).WithName("copy.mp3").Build();
            var version = new FileVersionBuilder().WithContentObjectId(expired.ContentObjectId)
                .WithContentHash(expired.ContentHash).WithCreatedBy(UserId).Build();
            version.FileId = copy.Id;
            db.Files.Add(copy);
            db.FileVersions.Add(version);
            await db.SaveChangesAsync(Ct);

            return expired.ContentObject;
        });

        using var scope = Factory.Services.CreateScope();
        var worker = ActivatorUtilities.CreateInstance<OrphanedCleanupWorker>(scope.ServiceProvider);
        var deleted = await worker.DeleteOrphanedContentObjectAsync(content,
            scope.ServiceProvider.GetRequiredService<Alexandria.Common.IUnitOfWork>(), Ct);

        deleted.Should().BeFalse();
        (await VersionExistsAsync(song.VersionId)).Should().BeTrue();
        (await ItemsAsync(playlistId)).Should().ContainSingle();
    }

    private SignedUrl NewLink(string token, Guid fileId, Guid? versionId) => new()
    {
        Id = Guid.NewGuid(),
        FileId = fileId,
        FileVersionId = versionId,
        Token = token,
        CreatorId = UserId,
        ExpiresAt = DateTime.UtcNow.AddDays(7),
        CreatedAt = DateTime.UtcNow,
    };
}
