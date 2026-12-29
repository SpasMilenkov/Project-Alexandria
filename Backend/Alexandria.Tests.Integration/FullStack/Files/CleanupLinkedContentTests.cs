using Alexandria.Common.Config;
using Alexandria.Common.Services;
using Alexandria.Data.Context;
using Alexandria.Data.Models;
using Alexandria.Data.Models.Enumerators;
using Alexandria.Services.Storage.Cleanup;
using Alexandria.Tests.Common.Builders;
using Alexandria.Tests.Common.Fixtures;
using Amazon.S3;
using Amazon.S3.Model;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;

namespace Alexandria.Tests.Integration.FullStack.Files;

/// <summary>
/// The cleanup of deleted content together with what hangs on it: playlist entries, share links,
/// and the previews and stream files in storage.
/// </summary>
public class CleanupLinkedContentTests(AlexandriaFixture fixture) : FullStackTestBase(fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static DateTime PastRetention => DateTime.UtcNow.AddDays(-31);

    private IAmazonS3 S3 => Factory.Services.GetRequiredService<IAmazonS3>();
    private S3Config Buckets => Factory.Services.GetRequiredService<IOptions<S3Config>>().Value;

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

    private async Task CleanUpAsync(IAmazonS3? s3 = null)
    {
        var worker = new OrphanedCleanupWorker(
            Factory.Services,
            s3 ?? S3,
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
            scope.ServiceProvider.GetRequiredService<Alexandria.Common.IUnitOfWork>(),
            scope.ServiceProvider.GetRequiredService<IContentStorageService>(), Ct);

        deleted.Should().Be(OrphanedDeleteResult.Skipped);
        (await VersionExistsAsync(song.VersionId)).Should().BeTrue();
        (await ItemsAsync(playlistId)).Should().ContainSingle();
    }

    [Fact]
    public async Task Cleanup_removesTheStoredFilesOfThatContentOnly()
    {
        var song = await SeedSongAsync("song.mp3");
        var other = await SeedSongAsync("other.mp3");
        var expired = await StoreFilesAsync(song);
        var kept = await StoreFilesAsync(other);
        await ExpireFileAsync(song);

        await CleanUpAsync();

        (await StoredAsync(expired)).Should().BeEmpty();
        (await StoredAsync(kept)).Should().BeEquivalentTo(kept);
    }

    [Fact]
    public async Task Cleanup_keepsStoredFilesThatOtherContentUses()
    {
        var song = await SeedSongAsync("song.mp3");
        var other = await SeedSongAsync("other.mp3");
        var stored = await StoreFilesAsync(song);
        await DbAsync(async db =>
        {
            var prefix = await db.TranspilationJobs.Where(j => j.Id == song.JobId)
                .Select(j => j.SegmentPrefix).SingleAsync(Ct);
            await db.TranspilationJobs.Where(j => j.Id == other.JobId)
                .ExecuteUpdateAsync(s => s.SetProperty(j => j.SegmentPrefix, prefix), Ct);

            return await db.Previews.Where(p => p.VersionId == song.VersionId && p.IsManual)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.VersionId, other.VersionId), Ct);
        });
        await ExpireFileAsync(song);

        await CleanUpAsync();

        (await VersionExistsAsync(song.VersionId)).Should().BeFalse();
        (await StoredAsync(stored)).Select(o => o.Key.Split('/')[0])
            .Should().BeEquivalentTo("track-covers", song.VersionId.ToString(), song.VersionId.ToString());
    }

    [Fact]
    public async Task Cleanup_thatCantReachStorage_stopsAfterTheFirstOne()
    {
        var songs = new[] { await SeedSongAsync("a.mp3"), await SeedSongAsync("b.mp3") };
        List<(string Bucket, string Key)> stored = [];
        foreach (var song in songs)
        {
            stored.AddRange(await StoreFilesAsync(song));
            await ExpireFileAsync(song);
        }

        using var unreachable = new AmazonS3Client("key", "secret",
            new AmazonS3Config { ServiceURL = "http://127.0.0.1:1", MaxErrorRetry = 0 });

        await CleanUpAsync(unreachable);

        (await DbAsync(db => db.FileVersions.CountAsync(Ct))).Should().Be(1);
        (await StoredAsync(stored)).Should().BeEquivalentTo(stored);

        await CleanUpAsync();

        (await DbAsync(db => db.FileVersions.CountAsync(Ct))).Should().Be(0);
        (await StoredAsync(stored)).Should().HaveCount(stored.Count / 2);
    }

    /// <summary>
    /// Stores the original, its previews, two segments and an uploaded cover, which leaves the
    /// generated thumbnail without a row.
    /// </summary>
    private async Task<List<(string Bucket, string Key)>> StoreFilesAsync(StreamableFileSeed song)
    {
        var prefix = $"{song.VersionId}/a/opus";
        var hash = await DbAsync(async db =>
        {
            var version = await db.FileVersions.Include(v => v.ContentObject).SingleAsync(v => v.Id == song.VersionId, Ct);
            var contentHash = Convert.ToHexStringLower(version.ContentObject.Hash);
            db.Previews.AddRange(
                NewPreview(song.VersionId, PreviewKind.Preview, $"previews/{contentHash}"),
                NewPreview(song.VersionId, PreviewKind.Thumbnail, $"track-covers/{song.VersionId}/cover"));
            await db.SaveChangesAsync(Ct);
            await db.TranspilationJobs.Where(j => j.Id == song.JobId)
                .ExecuteUpdateAsync(s => s.SetProperty(j => j.SegmentPrefix, prefix), Ct);

            return contentHash;
        });

        List<(string Bucket, string Key)> objects =
        [
            (Buckets.UploadBucket, $"content/{hash}"),
            (Buckets.PreviewBucket, $"previews/{hash}"),
            (Buckets.PreviewBucket, $"thumbnails/{hash}"),
            (Buckets.PreviewBucket, $"track-covers/{song.VersionId}/cover"),
            (Buckets.StreamingBucket, $"{prefix}/dash/manifest.mpd"),
            (Buckets.StreamingBucket, $"{prefix}/dash/chunk-0-1.m4s"),
        ];

        foreach (var (bucket, key) in objects)
        {
            await S3.PutObjectAsync(new PutObjectRequest
            {
                BucketName = bucket,
                Key = key,
                ContentBody = "bytes",
                DisableDefaultChecksumValidation = true,
            }, Ct);
        }

        return objects;
    }

    private async Task<List<(string Bucket, string Key)>> StoredAsync(IEnumerable<(string Bucket, string Key)> objects)
    {
        List<(string Bucket, string Key)> stored = [];

        foreach (var (bucket, key) in objects)
        {
            var listed = await S3.ListObjectsV2Async(
                new ListObjectsV2Request { BucketName = bucket, Prefix = key }, Ct);
            if (listed.S3Objects?.Count > 0) stored.Add((bucket, key));
        }

        return stored;
    }

    private static Preview NewPreview(Guid versionId, PreviewKind kind, string key) => new()
    {
        Id = Guid.NewGuid(),
        VersionId = versionId,
        Kind = kind,
        ObjectKey = key,
        MimeType = "image/webp",
        Size = 5,
        IsManual = kind == PreviewKind.Thumbnail,
        CreatedAt = DateTime.UtcNow,
    };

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
