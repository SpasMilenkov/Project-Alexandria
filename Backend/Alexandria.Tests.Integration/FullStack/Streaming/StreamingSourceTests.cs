using System.Net;
using System.Net.Http.Json;
using Alexandria.Common.Repositories;
using Alexandria.Data.Context;
using Alexandria.Data.Models.Enumerators;
using Alexandria.Dto.Files;
using Alexandria.Dto.Files.Streaming;
using Alexandria.Dto.Files.Streaming.Shuffle;
using Alexandria.Tests.Common.Builders;
using Alexandria.Tests.Common.Fixtures;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Alexandria.Tests.Integration.FullStack.Streaming;

public class StreamingSourceTests(AlexandriaFixture fixture) : FullStackTestBase(fixture)
{
    private const string Route = "/api/streaming/files";

    private static readonly DateTime SeedBase = new(2026, 9, 10, 12, 0, 0, DateTimeKind.Utc);

    private async Task<List<StreamableFileSeed>> SeedAudioAsync(int count)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AlexandriaDbContext>();
        var seeds = new List<StreamableFileSeed>(count);
        var ct = TestContext.Current.CancellationToken;
        for (var i = 0; i < count; i++)
            seeds.Add(await StreamingSeedHelper.SeedStreamableFileAsync(
                db, UserId, $"track-{i}.mp3", SeedBase.AddMinutes(i), 120.0, ct: ct));
        return seeds;
    }

    private async Task<PaginatedResult<MediaFileDto>> GetPageAsync(string query)
    {
        var response = await Auth.GetAsync($"{Route}?{query}",
            cancellationToken: TestContext.Current.CancellationToken);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<PaginatedResult<MediaFileDto>>(
            cancellationToken: TestContext.Current.CancellationToken))!;
    }

    [Fact]
    public async Task Library_anchor_returns_containing_page()
    {
        var seeds = await SeedAudioAsync(5);
        var ct = TestContext.Current.CancellationToken;

        // Library order is CreatedAt DESC: track-4, track-3, track-2, track-1, track-0.
        var page = await GetPageAsync(
            $"page=1&pageSize=2&isVideo=false&anchorFileId={seeds[2].FileId}");

        page.CurrentPage.Should().Be(2);
        page.TotalCount.Should().Be(5);
        page.Items.Select(i => i.FileId).Should()
            .Equal(seeds[2].FileId, seeds[1].FileId);
    }

    [Fact]
    public async Task Library_missing_anchor_returns_404()
    {
        await SeedAudioAsync(2);

        var response = await Auth.GetAsync(
            $"{Route}?page=1&pageSize=2&isVideo=false&anchorFileId={Guid.NewGuid()}",
            cancellationToken: TestContext.Current.CancellationToken);
        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Anchor_with_search_returns_400()
    {
        var seeds = await SeedAudioAsync(2);

        var response = await Auth.GetAsync(
            $"{Route}?page=1&pageSize=2&isVideo=false&query=track&anchorFileId={seeds[0].FileId}",
            cancellationToken: TestContext.Current.CancellationToken);
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Anchor_item_without_playlist_returns_400()
    {
        await SeedAudioAsync(1);

        var response = await Auth.GetAsync(
            $"{Route}?page=1&pageSize=2&isVideo=false&anchorFileId={Guid.NewGuid()}&anchorPlaylistItemId={Guid.NewGuid()}",
            cancellationToken: TestContext.Current.CancellationToken);
        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Playlist_pages_follow_item_order_and_keep_duplicates()
    {
        var seeds = await SeedAudioAsync(3);
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AlexandriaDbContext>();
        var ct = TestContext.Current.CancellationToken;
        var (playlistId, itemIds) = await StreamingSeedHelper.SeedPlaylistAsync(db, UserId, "mix",
            [seeds[0].JobId, seeds[1].JobId, seeds[0].JobId, seeds[2].JobId], ct);

        var first = await GetPageAsync($"playlistId={playlistId}&page=1&pageSize=2&isVideo=false");
        first.TotalCount.Should().Be(4);
        first.Items.Select(i => i.FileId).Should().Equal(seeds[0].FileId, seeds[1].FileId);

        var second = await GetPageAsync($"playlistId={playlistId}&page=2&pageSize=2&isVideo=false");
        second.Items.Select(i => i.FileId).Should().Equal(seeds[0].FileId, seeds[2].FileId);
        second.Items.Select(i => i.PlaylistItemId).Should().OnlyHaveUniqueItems();

        // File-only anchor resolves to the first eligible occurrence.
        var anchored = await GetPageAsync(
            $"playlistId={playlistId}&page=1&pageSize=2&isVideo=false&anchorFileId={seeds[0].FileId}");
        anchored.CurrentPage.Should().Be(1);
        anchored.Items.First().PlaylistItemId.Should().Be(itemIds[0]);

        // Exact item anchor locates its own page.
        var exact = await GetPageAsync(
            $"playlistId={playlistId}&page=1&pageSize=2&isVideo=false" +
            $"&anchorFileId={seeds[0].FileId}&anchorPlaylistItemId={itemIds[2]}");
        exact.CurrentPage.Should().Be(2);
        exact.Items.First().PlaylistItemId.Should().Be(itemIds[2]);
    }

    [Fact]
    public async Task Playlist_missing_anchor_and_foreign_playlist_return_404()
    {
        var seeds = await SeedAudioAsync(2);
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AlexandriaDbContext>();
        var ct = TestContext.Current.CancellationToken;
        var (playlistId, _) = await StreamingSeedHelper.SeedPlaylistAsync(db, UserId, "mix",
            [seeds[0].JobId, seeds[1].JobId], ct);

        var missing = await Auth.GetAsync(
            $"{Route}?playlistId={playlistId}&page=1&pageSize=2&isVideo=false&anchorFileId={Guid.NewGuid()}",
            cancellationToken: ct);
        missing.StatusCode.Should().Be(HttpStatusCode.NotFound);

        var foreign = await Auth.GetAsync(
            $"{Route}?playlistId={Guid.NewGuid()}&page=1&pageSize=2&isVideo=false",
            cancellationToken: ct);
        foreign.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Search_returns_ranked_owned_matches_with_pagination()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AlexandriaDbContext>();
        var ct = TestContext.Current.CancellationToken;

        var first = await StreamingSeedHelper.SeedStreamableFileAsync(
            db, UserId, "track-a.mp3", SeedBase.AddMinutes(1), 120.0, ct: ct);

        var second = await StreamingSeedHelper.SeedStreamableFileAsync(
            db, UserId, "track-b.mp3", SeedBase.AddMinutes(2), 120.0, ct: ct);

        var fallback = await StreamingSeedHelper.SeedStreamableFileAsync(
            db, UserId, "harbor-mixtape.mp3", SeedBase.AddMinutes(3), 120.0, ct: ct);

        var (_, foreignOwnerId) = await CreateOtherUserAsync();

        var foreign = await StreamingSeedHelper.SeedStreamableFileAsync(
            db, foreignOwnerId, "harbor-nights.mp3", SeedBase.AddMinutes(4), 120.0, ct: ct);

        foreach (var (seed, title) in new[]
                 {
                     (first, "Neon Harbor One"),
                     (second, "Neon Harbor Two"),
                     (foreign, "Harbor Nights"),
                 })
        {
            var metadata = await db.MediaMetadata.SingleAsync(m => m.FileId == seed.FileId, ct);

            metadata.Title = title;
        }

        await db.SaveChangesAsync(ct);

        var page1 = await GetPageAsync("page=1&pageSize=2&isVideo=false&query=harbor");

        page1.TotalCount.Should().Be(3);

        page1.Items.Select(i => i.FileId).Should()
            .BeEquivalentTo([first.FileId, second.FileId]);

        page1.Items.Select(i => i.FileId).Should()
            .NotContain(fallback.FileId)
            .And.NotContain(foreign.FileId);

        var page2 = await GetPageAsync("page=2&pageSize=2&isVideo=false&query=harbor");

        page2.TotalCount.Should().Be(3);
        page2.Items.Select(i => i.FileId).Should().Equal(fallback.FileId);
    }

    [Fact]
    public async Task Search_ranks_lyrics_matches_between_metadata_and_file_name_matches()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AlexandriaDbContext>();
        var ct = TestContext.Current.CancellationToken;

        var titled = await StreamingSeedHelper.SeedStreamableFileAsync(
            db, UserId, "song-a.mp3", SeedBase.AddMinutes(1), 120.0, ct: ct);

        var titledWithLyrics = await StreamingSeedHelper.SeedStreamableFileAsync(
            db, UserId, "song-b.mp3", SeedBase.AddMinutes(2), 120.0, ct: ct);

        var lyricsOnly = await StreamingSeedHelper.SeedStreamableFileAsync(
            db, UserId, "song-c.mp3", SeedBase.AddMinutes(3), 120.0, ct: ct);

        var fileNameOnly = await StreamingSeedHelper.SeedStreamableFileAsync(
            db, UserId, "ocean-tapes.mp3", SeedBase.AddMinutes(4), 120.0, ct: ct);

        var pendingLyrics = await StreamingSeedHelper.SeedStreamableFileAsync(
            db, UserId, "song-d.mp3", SeedBase.AddMinutes(5), 120.0, ct: ct);

        var (_, foreignOwnerId) = await CreateOtherUserAsync();

        var foreign = await StreamingSeedHelper.SeedStreamableFileAsync(
            db, foreignOwnerId, "song-e.mp3", SeedBase.AddMinutes(6), 120.0, ct: ct);

        foreach (var (seed, title) in new[] { (titled, "Ocean Drive"), (titledWithLyrics, "Ocean Eyes") })
        {
            var metadata = await db.MediaMetadata.SingleAsync(m => m.FileId == seed.FileId, ct);

            metadata.Title = title;
        }

        await db.SaveChangesAsync(ct);

        await StreamingSeedHelper.SeedLyricsAsync(
            db, UserId, titledWithLyrics.JobId, "Staring at the ocean", ct: ct);

        await StreamingSeedHelper.SeedLyricsAsync(
            db, UserId, lyricsOnly.JobId, "Line one\nWaves crash on the ocean floor", ct: ct);

        await StreamingSeedHelper.SeedLyricsAsync(
            db, UserId, pendingLyrics.JobId, "Another ocean song", status: LyricsStatus.PendingFetch, ct: ct);

        await StreamingSeedHelper.SeedLyricsAsync(
            db, foreignOwnerId, foreign.JobId, "Foreign ocean lyrics", ct: ct);

        var page = await GetPageAsync("page=1&pageSize=10&isVideo=false&query=ocean");

        page.TotalCount.Should().Be(4);

        page.Items.Take(2).Select(i => i.FileId).Should()
            .BeEquivalentTo([titled.FileId, titledWithLyrics.FileId]);

        page.Items.Skip(2).Select(i => i.FileId).Should()
            .Equal(lyricsOnly.FileId, fileNameOnly.FileId);

        page.Items.Single(i => i.FileId == lyricsOnly.FileId).LyricsSnippet.Should()
            .Be("Waves crash on the ocean floor");

        page.Items.Where(i => i.FileId != lyricsOnly.FileId).Should()
            .OnlyContain(i => i.LyricsSnippet == null);

        var pastEnd = await GetPageAsync("page=2&pageSize=10&isVideo=false&query=ocean");

        pastEnd.Items.Should().BeEmpty();
        pastEnd.TotalCount.Should().Be(4);
    }

    [Fact]
    public async Task Search_cyrillic_query_matches_metadata_and_synced_lyrics()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AlexandriaDbContext>();
        var ct = TestContext.Current.CancellationToken;

        var titled = await StreamingSeedHelper.SeedStreamableFileAsync(
            db, UserId, "track-1.mp3", SeedBase.AddMinutes(1), 120.0, ct: ct);

        var lyricsOnly = await StreamingSeedHelper.SeedStreamableFileAsync(
            db, UserId, "track-2.mp3", SeedBase.AddMinutes(2), 120.0, ct: ct);

        var metadata = await db.MediaMetadata.SingleAsync(m => m.FileId == titled.FileId, ct);

        metadata.Title = "Обичам те";
        await db.SaveChangesAsync(ct);

        await StreamingSeedHelper.SeedLyricsAsync(
            db, UserId, lyricsOnly.JobId, plainLyrics: null,
            syncedLyrics: "[00:01.00] Аз те обичам\n[00:04.00] Обичам те завинаги", ct: ct);

        var page = await GetPageAsync(
            $"page=1&pageSize=10&isVideo=false&query={Uri.EscapeDataString("обичам те")}");

        page.TotalCount.Should().Be(2);
        page.Items.Select(i => i.FileId).Should().Equal(titled.FileId, lyricsOnly.FileId);
        page.Items.Last().LyricsSnippet.Should().Be("Обичам те завинаги");
    }

    [Fact]
    public async Task Search_in_playlist_returns_only_its_playable_items()
    {
        var ct = TestContext.Current.CancellationToken;
        var seeds = await SeedAudioAsync(5);
        var repeated = seeds[0];
        var single = seeds[1];
        var unplayable = seeds[2];
        var lostVersion = seeds[3];
        var notInPlaylist = seeds[4];

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AlexandriaDbContext>();

        // The playlist points at a version whose transcode is gone. The file itself still
        // plays from the library through its other version.
        var version = await db.FileVersions.SingleAsync(v => v.Id == lostVersion.VersionId, ct);
        version.FileId = unplayable.FileId;
        version.VersionNumber = 2;
        var lostJob = await db.TranspilationJobs.SingleAsync(j => j.Id == lostVersion.JobId, ct);
        lostJob.DeletedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(ct);

        var (playlistId, itemIds) = await StreamingSeedHelper.SeedPlaylistAsync(db, UserId, "mix",
            [lostVersion.JobId, repeated.JobId, single.JobId, repeated.JobId], ct);

        var inPlaylist = await GetPageAsync(
            $"playlistId={playlistId}&page=1&pageSize=10&isVideo=false&query=track");

        inPlaylist.TotalCount.Should().Be(2);
        inPlaylist.Items.ToDictionary(i => i.FileId, i => i.PlaylistItemId).Should()
            .BeEquivalentTo(new Dictionary<Guid, Guid?>
            {
                [repeated.FileId] = itemIds[1],
                [single.FileId] = itemIds[2],
            });

        var library = await GetPageAsync("page=1&pageSize=10&isVideo=false&query=track");

        library.Items.Select(i => i.FileId).Should().BeEquivalentTo(
            [repeated.FileId, single.FileId, unplayable.FileId, notInPlaylist.FileId]);
        library.Items.Should().OnlyContain(i => i.PlaylistItemId == null);
    }

    [Fact]
    public async Task Size_is_the_current_versions_in_every_listing()
    {
        const long currentSize = 5_000;
        var ct = TestContext.Current.CancellationToken;
        var seed = (await SeedAudioAsync(1)).Single();

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AlexandriaDbContext>();

        // Not transcoded yet, so the track still plays from its first version.
        var newer = new FileVersionBuilder()
            .WithContentObject(new ContentObjectBuilder().Build())
            .WithCreatedBy(UserId)
            .WithMimeType("audio/mpeg")
            .WithVersionNumber(2)
            .WithSize(currentSize)
            .Build();
        var file = await db.Files.SingleAsync(f => f.Id == seed.FileId, ct);
        newer.FileId = file.Id;
        newer.File = file;
        db.FileVersions.Add(newer);
        await db.SaveChangesAsync(ct);

        file.CurrentVersionId = newer.Id;
        await db.SaveChangesAsync(ct);

        var (playlistId, itemIds) = await StreamingSeedHelper.SeedPlaylistAsync(
            db, UserId, "mix", [seed.JobId], ct);

        var single = await Auth.GetFromJsonAsync<MediaFileDto>($"{Route}/{seed.FileId}", ct);
        var library = await GetPageAsync("page=1&pageSize=10&isVideo=false");
        var playlist = await GetPageAsync($"playlistId={playlistId}&page=1&pageSize=10&isVideo=false");

        var files = scope.ServiceProvider.GetRequiredService<IFileRepository>();
        var libraryEntries = await files.GetPlaybackEntriesAsync(
            UserId,
            new PlaybackSourceDto { IsVideo = false },
            [new PlaybackSourceEntryRef { FileId = seed.FileId }],
            ct);
        var playlistEntries = await files.GetPlaybackEntriesAsync(
            UserId,
            new PlaybackSourceDto { IsVideo = false, PlaylistId = playlistId },
            [new PlaybackSourceEntryRef { FileId = seed.FileId, PlaylistItemId = itemIds[0] }],
            ct);

        single!.PlaybackVersionId.Should().Be(seed.VersionId);
        single.Size.Should().Be(currentSize);
        library.Items.Single().Size.Should().Be(currentSize);
        playlist.Items.Single().Size.Should().Be(currentSize);
        libraryEntries.Single().Size.Should().Be(currentSize);
        playlistEntries.Single().Size.Should().Be(currentSize);
    }

    [Fact]
    public async Task Favorite_shows_in_every_listing()
    {
        var ct = TestContext.Current.CancellationToken;
        var seeds = await SeedAudioAsync(2);
        var starred = seeds[0];
        var plain = seeds[1];

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AlexandriaDbContext>();
        var (playlistId, itemIds) = await StreamingSeedHelper.SeedPlaylistAsync(
            db, UserId, "mix", [starred.JobId, plain.JobId], ct);

        var saved = await Auth.PatchAsJsonAsync($"/api/files/{starred.FileId}/favorite", new { IsStarred = true }, ct);
        saved.StatusCode.Should().Be(HttpStatusCode.OK);

        var single = await Auth.GetFromJsonAsync<MediaFileDto>($"{Route}/{starred.FileId}", ct);
        var library = await GetPageAsync("page=1&pageSize=10&isVideo=false");
        var search = await GetPageAsync("page=1&pageSize=10&isVideo=false&query=track");
        var playlist = await GetPageAsync($"playlistId={playlistId}&page=1&pageSize=10&isVideo=false");

        var files = scope.ServiceProvider.GetRequiredService<IFileRepository>();
        var libraryEntries = await files.GetPlaybackEntriesAsync(
            UserId,
            new PlaybackSourceDto { IsVideo = false },
            [.. seeds.Select(s => new PlaybackSourceEntryRef { FileId = s.FileId })],
            ct);
        var playlistEntries = await files.GetPlaybackEntriesAsync(
            UserId,
            new PlaybackSourceDto { IsVideo = false, PlaylistId = playlistId },
            [.. seeds.Select((s, i) => new PlaybackSourceEntryRef { FileId = s.FileId, PlaylistItemId = itemIds[i] })],
            ct);

        single!.IsStarred.Should().BeTrue();
        foreach (var listing in new IEnumerable<MediaFileDto>[] { library.Items, search.Items, playlist.Items, libraryEntries, playlistEntries })
        {
            listing.Should().HaveCount(2);
            listing.Where(i => i.IsStarred).Select(i => i.FileId).Should().Equal(starred.FileId);
        }
    }
}
