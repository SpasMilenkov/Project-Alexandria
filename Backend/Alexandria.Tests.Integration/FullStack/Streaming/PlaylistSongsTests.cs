using System.Net;
using System.Net.Http.Json;
using Alexandria.Common.Policies;
using Alexandria.Data.Context;
using Alexandria.Data.Models;
using Alexandria.Data.Models.Enumerators;
using Alexandria.Dto.Files;
using Alexandria.Dto.Files.Streaming.Playlist;
using Alexandria.Tests.Common.Builders;
using Alexandria.Tests.Common.Fixtures;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Alexandria.Tests.Integration.FullStack.Streaming;

/// <summary>Adding files and folders to playlists: what the queries pick up and what they leave out.</summary>
public class PlaylistSongsTests(AlexandriaFixture fixture) : FullStackTestBase(fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Create_fromFolder_takesItsReadySongsFromSubfoldersToo()
    {
        var artist = await SeedDirectoryAsync(configure: d => d.WithName("Artist"));
        var album = await SeedDirectoryAsync(artist.Id, d => d.WithName("Album"));
        var elsewhere = await SeedDirectoryAsync(configure: d => d.WithName("Elsewhere"));

        var second = await SeedSongAsync("10 - b.mp3", album.Id);
        var first = await SeedSongAsync("2 - a.mp3", album.Id);
        var single = await SeedSongAsync("single.mp3", artist.Id);
        await SeedSongAsync("clip.mp4", album.Id, isVideo: true);
        await SeedSongAsync("other.mp3", elsewhere.Id);
        await SeedFileWithVersionAsync(f => f
            .WithName("waiting.mp3").WithMimeType("audio/mpeg").WithDirectory(album.Id));

        var created = await PostAsync<CreatedPlaylistDto>("/api/playlists",
            new { name = "Artist", directoryIds = new[] { artist.Id } }, HttpStatusCode.Created);

        created.Playlist.ItemCount.Should().Be(3);
        created.NotReadyCount.Should().Be(1);
        (await GetFileIdsAsync(created.Playlist.Id)).Should().Equal(single.FileId, first.FileId, second.FileId);
    }

    [Fact]
    public async Task Create_withNothingPlayable_leavesNoPlaylistBehind()
    {
        var folder = await SeedDirectoryAsync();

        var response = await Auth.PostAsJsonAsync("/api/playlists",
            new { name = "Empty", directoryIds = new[] { folder.Id } }, Ct);

        response.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        await WithDbAsync(async db => (await db.Playlists.AnyAsync(Ct)).Should().BeFalse());
    }

    [Fact]
    public async Task AddSongs_skipsPresentOnesAndBringsBackRemovedOnes()
    {
        var present = await SeedSongAsync("present.mp3");
        var removed = await SeedSongAsync("removed.mp3");
        var added = await SeedSongAsync("added.mp3");
        var (playlistId, itemIds) = await SeedPlaylistAsync(present.JobId, removed.JobId);
        (await Auth.DeleteAsync($"/api/playlists/{playlistId}/items/{itemIds[1]}", Ct)).EnsureSuccessStatusCode();

        // The current version of the song on the playlist now has a transcode of its own
        await SeedNewVersionAsync(present.FileId);

        var result = await PostAsync<AddPlaylistSongsResult>($"/api/playlists/{playlistId}/songs",
            new { fileIds = new[] { present.FileId, added.FileId, removed.FileId } }, HttpStatusCode.OK);

        result.Should().Be(new AddPlaylistSongsResult
        {
            AddedCount = 2,
            AlreadyInPlaylistCount = 1,
            NotReadyCount = 0,
        });
        (await GetFileIdsAsync(playlistId)).Should().Equal(present.FileId, added.FileId, removed.FileId);

        await WithDbAsync(async db =>
        {
            var items = await db.PlaylistItems.AsNoTracking()
                .Where(i => i.PlaylistId == playlistId).OrderBy(i => i.Position).ToListAsync(Ct);

            items.Should().HaveCount(3).And.OnlyContain(i => i.DeletedAt == null && !i.RemovedByUser);
            items.Select(i => i.Position).Should().OnlyHaveUniqueItems();
            items.Skip(1).Should().OnlyContain(i => i.AddedByUser);
        });
    }

    [Fact]
    public async Task AddSongs_fileWithANewerTranscodedVersion_usesTheCurrentVersion()
    {
        var song = await SeedSongAsync("song.mp3");
        var currentJobId = await SeedNewVersionAsync(song.FileId);
        var (playlistId, _) = await SeedPlaylistAsync();

        await PostAsync<AddPlaylistSongsResult>($"/api/playlists/{playlistId}/songs",
            new { fileIds = new[] { song.FileId } }, HttpStatusCode.OK);

        await WithDbAsync(async db => (await db.PlaylistItems.AsNoTracking()
                .SingleAsync(i => i.PlaylistId == playlistId, Ct))
            .TranspilationJobId.Should().Be(currentJobId));
    }

    [Fact]
    public async Task Playlist_listsItsTracksWithTheirMetadata()
    {
        var tagged = await SeedSongAsync("01 - tagged.mp3");
        var withoutMetadata = await SeedSongAsync("02 - plain.mp3");
        await WithDbAsync(async db =>
        {
            await db.MediaMetadata.Where(m => m.FileId == tagged.FileId)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(m => m.Title, "Tagged")
                    .SetProperty(m => m.Artist, "Artist")
                    .SetProperty(m => m.Album, "Album"), Ct);
            await db.MediaMetadata.Where(m => m.FileId == withoutMetadata.FileId).ExecuteDeleteAsync(Ct);
        });
        var (playlistId, _) = await SeedPlaylistAsync(withoutMetadata.JobId);

        var added = await PostAsync<PlaylistItemDto>($"/api/playlists/{playlistId}/items",
            new { transpilationJobId = tagged.JobId }, HttpStatusCode.Created);
        var playlist = await Auth.GetFromJsonAsync<PlaylistDetailDto>($"/api/playlists/{playlistId}", Ct);

        var expectedTagged = new { Title = "Tagged", Artist = "Artist", Album = "Album", Duration = 120.0 };
        added.Should().BeEquivalentTo(expectedTagged);
        playlist!.Items.Single(i => i.FileId == tagged.FileId).Should().BeEquivalentTo(expectedTagged);
        playlist.Items.Single(i => i.FileId == withoutMetadata.FileId).Should().BeEquivalentTo(new
        {
            FileName = "02 - plain.mp3",
            Title = (string?)null,
            Artist = (string?)null,
            Album = (string?)null,
            Duration = (double?)null,
        });
    }

    [Fact]
    public async Task Playlist_songInTrash_staysListedUntilItCannotBeRestored()
    {
        var kept = await SeedSongAsync("kept.mp3");
        var trashed = await SeedSongAsync("trashed.mp3");
        var (playlistId, _) = await SeedPlaylistAsync(trashed.JobId, kept.JobId);

        await SetTrashedAtAsync(trashed.FileId, DateTime.UtcNow.AddDays(-1));

        (await GetTrashStatesAsync(playlistId)).Should().Equal((trashed.FileId, true), (kept.FileId, false));
        (await GetItemCountAsync(playlistId)).Should().Be(2);

        await SetTrashedAtAsync(trashed.FileId, null);

        (await GetTrashStatesAsync(playlistId)).Should().Equal((trashed.FileId, false), (kept.FileId, false));

        await SetTrashedAtAsync(trashed.FileId, TrashRetentionPolicy.RestorableSince(DateTime.UtcNow).AddDays(-1));

        (await GetTrashStatesAsync(playlistId)).Should().Equal((kept.FileId, false));
        (await GetItemCountAsync(playlistId)).Should().Be(1);
    }

    [Fact]
    public async Task AddSongs_acrossUsers_exposesNothing()
    {
        var folder = await SeedDirectoryAsync();
        var song = await SeedSongAsync("mine.mp3", folder.Id);
        var (playlistId, _) = await SeedPlaylistAsync();
        var (other, otherId) = await CreateOtherUserAsync();

        var foreignPlaylist = await other.PostAsJsonAsync($"/api/playlists/{playlistId}/songs",
            new { fileIds = new[] { song.FileId } }, Ct);
        foreignPlaylist.StatusCode.Should().Be(HttpStatusCode.NotFound);

        var foreignSongs = await other.PostAsJsonAsync("/api/playlists",
            new { name = "Theirs", fileIds = new[] { song.FileId }, directoryIds = new[] { folder.Id } }, Ct);
        foreignSongs.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);

        await WithDbAsync(async db =>
            (await db.Playlists.AnyAsync(p => p.OwnerId == otherId, Ct)).Should().BeFalse());
    }

    private async Task<T> PostAsync<T>(string route, object body, HttpStatusCode expected)
    {
        var response = await Auth.PostAsJsonAsync(route, body, Ct);
        response.StatusCode.Should().Be(expected, await response.Content.ReadAsStringAsync(Ct));

        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    private async Task<IEnumerable<Guid>> GetFileIdsAsync(Guid playlistId)
    {
        var playlist = await Auth.GetFromJsonAsync<PlaylistDetailDto>($"/api/playlists/{playlistId}", Ct);

        return playlist!.Items.Select(i => i.FileId);
    }

    private async Task<IEnumerable<(Guid FileId, bool IsInTrash)>> GetTrashStatesAsync(Guid playlistId)
    {
        var playlist = await Auth.GetFromJsonAsync<PlaylistDetailDto>($"/api/playlists/{playlistId}", Ct);

        return playlist!.Items.Select(i => (i.FileId, i.IsInTrash));
    }

    private async Task<int> GetItemCountAsync(Guid playlistId)
    {
        var playlists = await Auth.GetFromJsonAsync<PaginatedResult<PlaylistDto>>(
            "/api/playlists?page=1&pageSize=15", Ct);

        return playlists!.Items.Single(p => p.Id == playlistId).ItemCount;
    }

    private Task SetTrashedAtAsync(Guid fileId, DateTime? trashedAt) => WithDbAsync(async db =>
    {
        await db.Files.Where(f => f.Id == fileId)
            .ExecuteUpdateAsync(s => s.SetProperty(f => f.DeletedAt, trashedAt), Ct);
        await db.FileVersions.Where(v => v.FileId == fileId)
            .ExecuteUpdateAsync(s => s.SetProperty(v => v.DeletedAt, trashedAt), Ct);
    });

    private async Task WithDbAsync(Func<AlexandriaDbContext, Task> action)
    {
        using var scope = Factory.Services.CreateScope();
        await action(scope.ServiceProvider.GetRequiredService<AlexandriaDbContext>());
    }

    private async Task<StreamableFileSeed> SeedSongAsync(string name, Guid? directoryId = null, bool isVideo = false)
    {
        StreamableFileSeed seed = null!;
        await WithDbAsync(async db =>
        {
            seed = await StreamingSeedHelper.SeedStreamableFileAsync(
                db, UserId, name, DateTime.UtcNow, 120, isVideo, Ct);
            await db.Files.Where(f => f.Id == seed.FileId)
                .ExecuteUpdateAsync(s => s.SetProperty(f => f.DirectoryId, directoryId), Ct);
        });

        return seed;
    }

    private async Task<(Guid PlaylistId, List<Guid> ItemIds)> SeedPlaylistAsync(params Guid[] jobIds)
    {
        (Guid, List<Guid>) seeded = default;
        await WithDbAsync(async db =>
            seeded = await StreamingSeedHelper.SeedPlaylistAsync(db, UserId, "Mix", jobIds, Ct));

        return seeded;
    }

    /// <summary>Uploads a second version with a finished transcode and returns that transcode's id.</summary>
    private async Task<Guid> SeedNewVersionAsync(Guid fileId)
    {
        var transcodeId = Guid.NewGuid();
        await WithDbAsync(async db =>
        {
            var file = await db.Files.SingleAsync(f => f.Id == fileId, Ct);
            var version = new FileVersionBuilder()
                .WithContentObject(new ContentObjectBuilder().Build())
                .WithCreatedBy(UserId)
                .WithMimeType("audio/mpeg")
                .WithVersionNumber(2)
                .WithFileId(fileId)
                .WithFile(file)
                .Build();
            var job = new JobBuilder()
                .WithStatus(JobStatus.Ready)
                .WithType(JobType.Transpilation)
                .WithUser(UserId)
                .WithCompletedAt(DateTime.UtcNow.AddDays(-1))
                .Build();

            db.FileVersions.Add(version);
            db.Set<Job>().Add(job);
            await db.SaveChangesAsync(Ct);

            file.CurrentVersionId = version.Id;
            db.TranspilationJobs.Add(new TranspilationJob
            {
                Id = transcodeId,
                VersionId = version.Id,
                JobId = job.Id,
                UserId = UserId,
                SegmentPrefix = $"seg-{version.Id:N}",
                CreatedAt = DateTime.UtcNow,
            });
            db.Set<StreamingRepresentation>().Add(new StreamingRepresentation
            {
                Id = Guid.NewGuid(),
                TranspilationId = transcodeId,
                Codec = StreamCodec.Opus,
                Status = RepresentationStatus.Ready,
                Size = 1024,
                CreatedAt = DateTime.UtcNow,
            });
            await db.SaveChangesAsync(Ct);
        });

        return transcodeId;
    }
}
