using Alexandria.Common;
using Alexandria.Common.Repositories;
using Alexandria.Common.Services;
using Alexandria.Common.Settings.Values;
using Alexandria.Data.Models;
using Alexandria.Data.Models.Enumerators;
using Alexandria.Dto.Files.Streaming.Playlist;
using Alexandria.Dto.Links;
using AwesomeAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using AutoPlaylistSyncService = Alexandria.Services.Streaming.Playlists.AutoPlaylistSyncService;

namespace Alexandria.Tests.Unit.Streaming;

public class AutoPlaylistSyncServiceTests
{
    private static readonly Guid Owner = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");
    private static readonly Guid FileOne = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid FileTwo = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid JobOne = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid PlaylistId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid ItemId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();
    private readonly IPlaylistRepository _playlists = Substitute.For<IPlaylistRepository>();
    private readonly INoteLinkRepository _noteLinks = Substitute.For<INoteLinkRepository>();
    private readonly IJobRepository _jobs = Substitute.For<IJobRepository>();
    private readonly ITagRepository _tags = Substitute.For<ITagRepository>();
    private readonly IAutoPlaylistGroupingService _grouping = Substitute.For<IAutoPlaylistGroupingService>();
    private readonly IPlaylistJobResolver _resolver = Substitute.For<IPlaylistJobResolver>();
    private readonly IUserSettingsService _settings = Substitute.For<IUserSettingsService>();
    private readonly IServiceScopeFactory _scopeFactory = Substitute.For<IServiceScopeFactory>();
    private readonly RecordingAsyncDisposable _ownerLock = new();

    public AutoPlaylistSyncServiceTests()
    {
        _unitOfWork.Playlists.Returns(_playlists);
        _unitOfWork.Tags.Returns(_tags);
        _unitOfWork.Jobs.Returns(_jobs);
        _unitOfWork.NoteLinks.Returns(_noteLinks);
        _noteLinks.CountBacklinksAsync(
                LinkTargetKind.Playlist, Arg.Any<IReadOnlyCollection<Guid>>(), Owner, Arg.Any<CancellationToken>())
            .Returns(new List<BacklinkCount>());
        _playlists.AcquireOwnerSyncLockAsync(Arg.Any<Guid>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IAsyncDisposable>(_ownerLock));
        _jobs.AddAsync(Arg.Any<Job>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<Job>());
        var scope = Substitute.For<IServiceScope>();
        var provider = Substitute.For<IServiceProvider>();
        provider.GetService(typeof(IUnitOfWork)).Returns(_unitOfWork);
        scope.ServiceProvider.Returns(provider);
        _scopeFactory.CreateScope().Returns(scope);
        _settings.GetBehaviorAsync(Owner, Arg.Any<CancellationToken>())
            .Returns(new BehaviorSettingsValue());
        _playlists.GetSupersededGenrePlaylistIdsAsync(Owner, Arg.Any<CancellationToken>())
            .Returns(new List<Guid>());
        _playlists.GetOwnerAutoPlaylistIdsForFilesAsync(
                Owner, Arg.Any<Guid[]>(), Arg.Any<CancellationToken>())
            .Returns(new List<Guid>());
        _playlists.GetItemsIncludingDeletedForPlaylistsAsync(
                Arg.Any<Guid[]>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, IReadOnlyList<PlaylistItemState>>());
    }

    private AutoPlaylistSyncService CreateSut(int minTracks = 10, int minAlbumTracks = 2)
    {
        _settings.GetBehaviorAsync(Owner, Arg.Any<CancellationToken>())
            .Returns(new BehaviorSettingsValue
            {
                AutoPlaylistMinTracks = minTracks,
                AutoPlaylistMinAlbumTracks = minAlbumTracks,
            });
        return new AutoPlaylistSyncService(
            _unitOfWork,
            _grouping,
            _resolver,
            _settings,
            _scopeFactory,
            NullLogger<AutoPlaylistSyncService>.Instance);
    }

    private static AutoPlaylistGroupingResult GroupingWithArtist() => new(
        [new ArtistGroup("arcane", "Arcane", [FileOne, FileTwo])],
        [],
        [],
        [],
        [],
        []);

    private void GivenResolutions(params (Guid File, Guid? Job)[] resolutions)
    {
        _resolver.ResolveForOwnerAsync(Owner, Arg.Any<CancellationToken>())
            .Returns(resolutions
                .Select(r => new PlaylistJobResolution(r.File, r.Job))
                .ToList());
    }

    private void GivenGrouping(AutoPlaylistGroupingResult grouping)
    {
        _grouping.GetGroupingAsync(Owner, Arg.Any<CancellationToken>()).Returns(grouping);
    }

    private void GivenItems(Guid playlistId, params PlaylistItemState[] items)
    {
        _playlists.GetItemsIncludingDeletedForPlaylistsAsync(
                Arg.Any<Guid[]>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, IReadOnlyList<PlaylistItemState>>
            {
                [playlistId] = items
            });
    }

    private List<AutoPlaylistDiff> CaptureDiffs()
    {
        var captured = new List<AutoPlaylistDiff>();

        _playlists.ApplyAutoDiffsAsync(
                Arg.Any<Guid>(),
                Arg.Do<IReadOnlyList<AutoPlaylistDiff>>(diffs => captured.AddRange(diffs)),
                Arg.Any<DateTime>(),
                Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);

        return captured;
    }

    private static Playlist AlbumPlaylist(string artistKey, bool starred = false) => new()
    {
        Id = Guid.NewGuid(),
        Name = artistKey,
        OwnerId = Owner,
        IsAutoGenerated = true,
        IsStarred = starred,
        AutoGroupKind = AutoGroupKind.Album,
        AutoArtistKey = artistKey,
        AutoAlbumKey = "persona",
    };

    private static AutoPlaylistGroupingResult GroupingWithAlbum() => new(
        [],
        [
            new AlbumGroup("atlus", "persona", "ATLUS", "Persona",
                new HashSet<string> { "atlus", "lyn" }, [FileOne, FileTwo]),
        ],
        [],
        [],
        [],
        []);

    private static PlaylistItemState LiveItem(Guid jobId) => new(Guid.NewGuid(), jobId, false, false, false, null);

    private void GivenAlbumPlaylists(params Playlist[] playlists)
    {
        _playlists.GetAutoAlbumPlaylistsAsync(Owner, "persona", Arg.Any<CancellationToken>())
            .Returns(playlists);
        _playlists.GetOwnerAutoPlaylistsAsync(Owner, Arg.Any<CancellationToken>())
            .Returns(playlists);
    }

    [Fact]
    public async Task SyncOwnerAsync_split_album_keeps_the_largest_playlist_and_deletes_the_rest()
    {
        var jobTwo = Guid.NewGuid();
        var small = AlbumPlaylist("lyn");
        var large = AlbumPlaylist("atlus");
        GivenGrouping(GroupingWithAlbum());
        GivenResolutions((FileOne, JobOne), (FileTwo, jobTwo));
        GivenAlbumPlaylists(small, large);
        GivenItems(large.Id, LiveItem(JobOne));
        var diffs = CaptureDiffs();

        await CreateSut().SyncOwnerAsync(Owner, TestContext.Current.CancellationToken);

        var diff = diffs.Should().ContainSingle().Subject;
        diff.PlaylistId.Should().Be(large.Id);
        diff.Diff.AddJobIds.Should().Equal(jobTwo);
        await _playlists.Received(1).SoftDeleteAsync(small.Id, Owner, Arg.Any<CancellationToken>());
        await _playlists.DidNotReceive().SoftDeleteAsync(large.Id, Owner, Arg.Any<CancellationToken>());
        await _playlists.DidNotReceive().CreateAsync(Arg.Any<Playlist>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SyncOwnerAsync_split_album_prefers_the_playlist_the_user_changed()
    {
        var starred = AlbumPlaylist("lyn", starred: true);
        var large = AlbumPlaylist("atlus");
        GivenGrouping(GroupingWithAlbum());
        GivenResolutions((FileOne, JobOne), (FileTwo, Guid.NewGuid()));
        GivenAlbumPlaylists(large, starred);
        GivenItems(large.Id, LiveItem(JobOne));
        var diffs = CaptureDiffs();

        await CreateSut().SyncOwnerAsync(Owner, TestContext.Current.CancellationToken);

        var diff = diffs.Should().ContainSingle().Subject;
        diff.PlaylistId.Should().Be(starred.Id);
        diff.Diff.AddJobIds.Should().HaveCount(2);
        await _playlists.Received(1).SoftDeleteAsync(large.Id, Owner, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SyncOwnerAsync_album_under_a_guest_moves_to_the_main_artist_after_duplicates_are_deleted()
    {
        var kept = AlbumPlaylist("lyn");
        var duplicate = AlbumPlaylist("atlus");
        GivenGrouping(GroupingWithAlbum());
        GivenResolutions((FileOne, JobOne), (FileTwo, Guid.NewGuid()));
        GivenAlbumPlaylists(kept, duplicate);
        GivenItems(kept.Id, LiveItem(JobOne));

        await CreateSut().SyncOwnerAsync(Owner, TestContext.Current.CancellationToken);

        Received.InOrder(() =>
        {
            _playlists.SoftDeleteAsync(duplicate.Id, Owner, Arg.Any<CancellationToken>());
            _playlists.SetAutoAlbumArtistAsync(kept.Id, "atlus", "ATLUS - Persona", Arg.Any<CancellationToken>());
        });
    }

    [Fact]
    public async Task SyncOwnerAsync_album_the_user_changed_moves_to_the_main_artist_but_keeps_its_name()
    {
        var starred = AlbumPlaylist("lyn", starred: true);
        GivenGrouping(GroupingWithAlbum());
        GivenResolutions((FileOne, JobOne), (FileTwo, Guid.NewGuid()));
        GivenAlbumPlaylists(starred);

        await CreateSut().SyncOwnerAsync(Owner, TestContext.Current.CancellationToken);

        await _playlists.Received(1).SetAutoAlbumArtistAsync(
            starred.Id, "atlus", null, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SyncOwnerAsync_deletes_playlist_whose_group_is_gone()
    {
        GivenGrouping(new AutoPlaylistGroupingResult([], [], [], [], [], []));
        GivenResolutions();
        _playlists.GetOwnerAutoPlaylistsAsync(Owner, Arg.Any<CancellationToken>())
            .Returns(new List<Playlist> { AutoPlaylist() });

        await CreateSut().SyncOwnerAsync(Owner, TestContext.Current.CancellationToken);

        await _playlists.Received(1).SoftDeleteAsync(PlaylistId, Owner, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SyncOwnerAsync_deletes_single_track_artist_playlist_unless_the_user_changed_it()
    {
        var edited = AutoPlaylist();
        edited.Id = Guid.NewGuid();
        edited.AutoArtistKey = "beta";
        edited.UpdatedAt = DateTime.UtcNow;
        GivenGrouping(new AutoPlaylistGroupingResult(
            [new ArtistGroup("arcane", "Arcane", [FileOne]), new ArtistGroup("beta", "Beta", [FileOne])],
            [], [], [], [], []));
        GivenResolutions((FileOne, JobOne));
        _playlists.GetAutoPlaylistAsync(
                Owner, Arg.Any<AutoGroupKind>(), Arg.Any<string?>(), Arg.Any<string?>(),
                Arg.Any<Guid?>(), Arg.Any<string?>(), Arg.Any<int?>(), Arg.Any<CancellationToken>())
            .Returns((Playlist?)null);
        _playlists.GetOwnerAutoPlaylistsAsync(Owner, Arg.Any<CancellationToken>())
            .Returns(new List<Playlist> { AutoPlaylist(), edited });

        await CreateSut().SyncOwnerAsync(Owner, TestContext.Current.CancellationToken);

        await _playlists.Received(1).SoftDeleteAsync(PlaylistId, Owner, Arg.Any<CancellationToken>());
        await _playlists.DidNotReceive().SoftDeleteAsync(edited.Id, Owner, Arg.Any<CancellationToken>());
        await _playlists.DidNotReceive().CreateAsync(Arg.Any<Playlist>(), Arg.Any<CancellationToken>());
    }

    private static AutoPlaylistGroupingResult GroupingWithSingleTrackAlbum() => new(
        [],
        [new AlbumGroup("atlus", "persona", "ATLUS", "Persona", new HashSet<string> { "atlus" }, [FileOne])],
        [],
        [],
        [],
        []);

    [Fact]
    public async Task SyncOwnerAsync_single_track_album_gets_no_playlist()
    {
        GivenGrouping(GroupingWithSingleTrackAlbum());
        GivenResolutions((FileOne, JobOne));
        GivenAlbumPlaylists();

        await CreateSut().SyncOwnerAsync(Owner, TestContext.Current.CancellationToken);

        await _playlists.DidNotReceive().CreateAsync(Arg.Any<Playlist>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SyncOwnerAsync_deletes_album_playlist_below_its_minimum()
    {
        var single = AlbumPlaylist("atlus");
        GivenGrouping(GroupingWithSingleTrackAlbum());
        GivenResolutions((FileOne, JobOne));
        GivenAlbumPlaylists(single);

        await CreateSut().SyncOwnerAsync(Owner, TestContext.Current.CancellationToken);

        await _playlists.Received(1).SoftDeleteAsync(single.Id, Owner, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SyncOwnerAsync_keeps_album_playlist_below_its_minimum_the_user_changed()
    {
        var starred = AlbumPlaylist("atlus", starred: true);
        GivenGrouping(GroupingWithSingleTrackAlbum());
        GivenResolutions((FileOne, JobOne));
        GivenAlbumPlaylists(starred);

        await CreateSut().SyncOwnerAsync(Owner, TestContext.Current.CancellationToken);

        await _playlists.DidNotReceive().SoftDeleteAsync(
            Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SyncOwnerAsync_keeps_album_playlist_below_its_minimum_a_note_links_to()
    {
        var linked = AlbumPlaylist("atlus");
        GivenGrouping(GroupingWithSingleTrackAlbum());
        GivenResolutions((FileOne, JobOne));
        GivenAlbumPlaylists(linked);
        _noteLinks.CountBacklinksAsync(
                LinkTargetKind.Playlist, Arg.Any<IReadOnlyCollection<Guid>>(), Owner, Arg.Any<CancellationToken>())
            .Returns(new List<BacklinkCount> { new() { TargetId = linked.Id, Count = 1 } });

        await CreateSut().SyncOwnerAsync(Owner, TestContext.Current.CancellationToken);

        await _playlists.DidNotReceive().SoftDeleteAsync(
            Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SyncOwnerAsync_stamps_playlists_with_the_time_the_run_started()
    {
        var album = AlbumPlaylist("atlus");
        GivenGrouping(GroupingWithSingleTrackAlbum());
        GivenResolutions((FileOne, JobOne));
        GivenAlbumPlaylists(album);
        DateTime? stamped = null;
        _playlists.ApplyAutoDiffsAsync(
                Owner, Arg.Any<IReadOnlyList<AutoPlaylistDiff>>(),
                Arg.Do<DateTime>(at => stamped = at), Arg.Any<CancellationToken>())
            .Returns(Task.CompletedTask);
        Job? run = null;
        _jobs.AddAsync(Arg.Do<Job>(job => run = job), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<Job>());

        await CreateSut(minAlbumTracks: 1).SyncOwnerAsync(Owner, TestContext.Current.CancellationToken);

        stamped.Should().NotBeNull();
        stamped.Should().Be(run!.StartedAt);
    }

    [Fact]
    public async Task SyncOwnerAsync_keeps_single_track_album_playlist_when_the_minimum_is_one()
    {
        var single = AlbumPlaylist("atlus");
        GivenGrouping(GroupingWithSingleTrackAlbum());
        GivenResolutions((FileOne, JobOne));
        GivenAlbumPlaylists(single);

        await CreateSut(minAlbumTracks: 1).SyncOwnerAsync(Owner, TestContext.Current.CancellationToken);

        await _playlists.DidNotReceive().SoftDeleteAsync(
            Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SyncOwnerAsync_deletes_tag_playlist_below_its_minimum()
    {
        var tagId = Guid.NewGuid();
        var tagPlaylist = new Playlist
        {
            Id = PlaylistId,
            Name = "Rock",
            OwnerId = Owner,
            IsAutoGenerated = true,
            AutoGroupKind = AutoGroupKind.Tag,
            AutoTagId = tagId,
        };
        GivenGrouping(new AutoPlaylistGroupingResult(
            [], [], [new TagGroup(tagId, null, [FileOne, FileTwo])], [], [], []));
        GivenResolutions((FileOne, JobOne), (FileTwo, Guid.NewGuid()));
        _playlists.GetAutoPlaylistAsync(
                Owner, AutoGroupKind.Tag, null, null, tagId, null, null, Arg.Any<CancellationToken>())
            .Returns(tagPlaylist);
        _playlists.GetOwnerAutoPlaylistsAsync(Owner, Arg.Any<CancellationToken>())
            .Returns(new List<Playlist> { tagPlaylist });

        await CreateSut(minTracks: 3).SyncOwnerAsync(Owner, TestContext.Current.CancellationToken);

        await _playlists.Received(1).SoftDeleteAsync(PlaylistId, Owner, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SyncOwnerAsync_deletes_artist_playlist_without_streamable_tracks()
    {
        GivenGrouping(GroupingWithArtist());
        GivenResolutions();
        _playlists.GetAutoPlaylistAsync(
                Owner, AutoGroupKind.Artist, "arcane", null, null, null, null, Arg.Any<CancellationToken>())
            .Returns(AutoPlaylist());
        _playlists.GetOwnerAutoPlaylistsAsync(Owner, Arg.Any<CancellationToken>())
            .Returns(new List<Playlist> { AutoPlaylist() });

        await CreateSut().SyncOwnerAsync(Owner, TestContext.Current.CancellationToken);

        await _playlists.Received(1).SoftDeleteAsync(PlaylistId, Owner, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SyncOwnerAsync_untranscoded_copy_does_not_hold_an_album_playlist()
    {
        var album = AlbumPlaylist("atlus");
        GivenGrouping(GroupingWithAlbum());
        GivenResolutions((FileOne, JobOne));
        GivenAlbumPlaylists(album);

        await CreateSut().SyncOwnerAsync(Owner, TestContext.Current.CancellationToken);

        await _playlists.Received(1).SoftDeleteAsync(album.Id, Owner, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SyncOwnerAsync_waiting_transcode_holds_an_album_playlist()
    {
        var album = AlbumPlaylist("atlus");
        GivenGrouping(GroupingWithAlbum());
        GivenResolutions((FileOne, JobOne), (FileTwo, null));
        GivenAlbumPlaylists(album);

        await CreateSut().SyncOwnerAsync(Owner, TestContext.Current.CancellationToken);

        await _playlists.DidNotReceive().SoftDeleteAsync(
            Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SyncOwnerAsync_waiting_transcode_does_not_create_a_playlist_yet()
    {
        GivenGrouping(GroupingWithAlbum());
        GivenResolutions((FileOne, JobOne), (FileTwo, null));
        GivenAlbumPlaylists();

        await CreateSut().SyncOwnerAsync(Owner, TestContext.Current.CancellationToken);

        await _playlists.DidNotReceive().CreateAsync(Arg.Any<Playlist>(), Arg.Any<CancellationToken>());
    }

    private static Playlist AutoPlaylist() => new()
    {
        Id = PlaylistId,
        Name = "Arcane",
        OwnerId = Owner,
        IsAutoGenerated = true,
        AutoGroupKind = AutoGroupKind.Artist,
        AutoArtistKey = "arcane",
    };

    [Fact]
    public async Task SyncFileAsync_creates_playlist_on_first_match_and_adds_job()
    {
        GivenGrouping(GroupingWithArtist());
        GivenResolutions((FileOne, JobOne), (FileTwo, Guid.NewGuid()));
        _playlists.GetAutoPlaylistAsync(
                Owner, AutoGroupKind.Artist, "arcane", null, null, null, null, Arg.Any<CancellationToken>())
            .Returns((Playlist?)null);
        Playlist? created = null;
        _playlists.CreateAsync(Arg.Any<Playlist>(), Arg.Any<CancellationToken>())
            .Returns(call => created = call.Arg<Playlist>());
        var diffs = CaptureDiffs();

        var result = await CreateSut().SyncFileAsync(FileOne, Owner, TestContext.Current.CancellationToken);

        created.Should().NotBeNull();
        created.OwnerId.Should().Be(Owner);
        created.IsAutoGenerated.Should().BeTrue();
        created.AutoGroupKind.Should().Be(AutoGroupKind.Artist);
        created.AutoArtistKey.Should().Be("arcane");
        created.Name.Should().Be("Arcane");

        diffs.Should().ContainSingle();
        diffs[0].PlaylistId.Should().Be(created.Id);
        diffs[0].Diff.AddJobIds.Should().HaveCount(2).And.Contain(JobOne);
        diffs[0].Diff.ReviveItemIds.Should().BeEmpty();
        diffs[0].Diff.RemoveItemIds.Should().BeEmpty();

        result.Should().Be(new AutoPlaylistSyncResult(1, 2, 0, 0));
    }

    [Fact]
    public async Task SyncFileAsync_skips_create_when_nothing_resolves()
    {
        GivenGrouping(GroupingWithArtist());
        GivenResolutions();
        _playlists.GetAutoPlaylistAsync(
                Owner, AutoGroupKind.Artist, "arcane", null, null, null, null, Arg.Any<CancellationToken>())
            .Returns((Playlist?)null);

        var result = await CreateSut().SyncFileAsync(FileOne, Owner, TestContext.Current.CancellationToken);

        await _playlists.DidNotReceive().CreateAsync(
            Arg.Any<Playlist>(), Arg.Any<CancellationToken>());
        await _playlists.DidNotReceive().ApplyAutoDiffsAsync(
            Arg.Any<Guid>(),
            Arg.Any<IReadOnlyList<AutoPlaylistDiff>>(),
            Arg.Any<DateTime>(),
            Arg.Any<CancellationToken>());
        result.Should().Be(new AutoPlaylistSyncResult(0, 0, 0, 0));
    }

    [Fact]
    public async Task SyncFileAsync_user_tombstone_blocks_readd()
    {
        GivenGrouping(GroupingWithArtist());
        GivenResolutions((FileOne, JobOne));
        _playlists.GetAutoPlaylistAsync(
                Owner, AutoGroupKind.Artist, "arcane", null, null, null, null, Arg.Any<CancellationToken>())
            .Returns(AutoPlaylist());
        GivenItems(PlaylistId,
            new PlaylistItemState(ItemId, JobOne, true, true, false, DateTime.UtcNow));
        var diffs = CaptureDiffs();

        var result = await CreateSut().SyncFileAsync(FileOne, Owner, TestContext.Current.CancellationToken);

        diffs.Should().ContainSingle();
        diffs[0].Diff.AddJobIds.Should().BeEmpty();
        diffs[0].Diff.ReviveItemIds.Should().BeEmpty();
        diffs[0].Diff.RemoveItemIds.Should().BeEmpty();
        result.Should().Be(new AutoPlaylistSyncResult(1, 0, 0, 0));
    }

    [Fact]
    public async Task SyncFileAsync_removes_file_from_grouping_it_left()
    {
        GivenGrouping(new AutoPlaylistGroupingResult([], [], [], [], [], []));
        GivenResolutions((FileOne, JobOne));
        _playlists.GetOwnerAutoPlaylistIdsForFilesAsync(
                Owner, Arg.Is<Guid[]>(ids => ids.Contains(FileOne)), Arg.Any<CancellationToken>())
            .Returns(new List<Guid> { PlaylistId });
        var starred = AutoPlaylist();
        starred.IsStarred = true;
        _playlists.GetByIdAsync(PlaylistId, Arg.Any<CancellationToken>()).Returns(starred);
        GivenItems(PlaylistId,
            new PlaylistItemState(ItemId, JobOne, false, false, false, null));
        var diffs = CaptureDiffs();

        var result = await CreateSut().SyncFileAsync(FileOne, Owner, TestContext.Current.CancellationToken);

        diffs.Should().ContainSingle();
        diffs[0].Diff.RemoveItemIds.Should().Equal(ItemId);
        result.Should().Be(new AutoPlaylistSyncResult(1, 0, 0, 1));
    }

    [Fact]
    public async Task SyncFileAsync_file_matching_nothing_touches_nothing()
    {
        GivenGrouping(new AutoPlaylistGroupingResult([], [], [], [], [], []));
        GivenResolutions((FileOne, JobOne));

        var result = await CreateSut().SyncFileAsync(FileOne, Owner, TestContext.Current.CancellationToken);

        await _playlists.DidNotReceive().CreateAsync(
            Arg.Any<Playlist>(), Arg.Any<CancellationToken>());
        await _playlists.DidNotReceive().ApplyAutoDiffsAsync(
            Arg.Any<Guid>(),
            Arg.Any<IReadOnlyList<AutoPlaylistDiff>>(),
            Arg.Any<DateTime>(),
            Arg.Any<CancellationToken>());
        result.Should().Be(new AutoPlaylistSyncResult(0, 0, 0, 0));
    }

    [Fact]
    public async Task SyncFilesAsync_deduplicates_file_ids_and_reads_one_owner_snapshot()
    {
        GivenGrouping(new AutoPlaylistGroupingResult(
            [
                new ArtistGroup("alpha", "Alpha", [FileOne, FileTwo]),
                new ArtistGroup("beta", "Beta", [FileOne, FileTwo]),
            ],
            [],
            [],
            [],
            [],
            []));
        GivenResolutions((FileOne, JobOne), (FileTwo, Guid.NewGuid()));
        _playlists.GetAutoPlaylistAsync(
                Owner, Arg.Any<AutoGroupKind>(), Arg.Any<string?>(), Arg.Any<string?>(),
                Arg.Any<Guid?>(), Arg.Any<string?>(), Arg.Any<int?>(), Arg.Any<CancellationToken>())
            .Returns((Playlist?)null);
        _playlists.CreateAsync(Arg.Any<Playlist>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<Playlist>());
        var diffs = CaptureDiffs();

        var result = await CreateSut().SyncFilesAsync(
            Owner, [FileOne, FileOne, FileTwo], TestContext.Current.CancellationToken);

        await _grouping.Received(1).GetGroupingAsync(Owner, Arg.Any<CancellationToken>());
        await _resolver.Received(1).ResolveForOwnerAsync(Owner, Arg.Any<CancellationToken>());
        await _playlists.Received(1).GetOwnerAutoPlaylistIdsForFilesAsync(
            Owner,
            Arg.Is<Guid[]>(ids =>
                ids.Length == 2 && ids.Contains(FileOne) && ids.Contains(FileTwo)),
            Arg.Any<CancellationToken>());
        await _playlists.Received(1).GetItemsIncludingDeletedForPlaylistsAsync(
            Arg.Is<Guid[]>(ids => ids.Length == 2),
            Arg.Any<CancellationToken>());
        await _playlists.Received(1).ApplyAutoDiffsAsync(
            Owner,
            Arg.Any<IReadOnlyList<AutoPlaylistDiff>>(),
            Arg.Any<DateTime>(),
            Arg.Any<CancellationToken>());
        await _playlists.Received(2).CreateAsync(
            Arg.Any<Playlist>(), Arg.Any<CancellationToken>());
        diffs.Should().HaveCount(2);
        result.PlaylistsSynced.Should().Be(2);
    }

    [Fact]
    public async Task SyncOwnerAsync_creates_playlist_per_kind_with_desired_jobs()
    {
        var tagId = Guid.NewGuid();
        GivenGrouping(new AutoPlaylistGroupingResult(
            [new ArtistGroup("arcane", "Arcane", [FileOne, FileTwo])],
            [new AlbumGroup("arcane", "lol", "Arcane", "LoL", new HashSet<string> { "arcane" }, [FileOne])],
            [new TagGroup(tagId, null, [FileOne])],
            [new GenreFallbackGroup("rock", "Rock", [FileOne])],
            [],
            []));
        GivenResolutions((FileOne, JobOne), (FileTwo, Guid.NewGuid()));
        _playlists.GetAutoPlaylistAsync(
                Owner, Arg.Any<AutoGroupKind>(), Arg.Any<string?>(), Arg.Any<string?>(),
                Arg.Any<Guid?>(), Arg.Any<string?>(), Arg.Any<int?>(), Arg.Any<CancellationToken>())
            .Returns((Playlist?)null);
        _playlists.CreateAsync(Arg.Any<Playlist>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<Playlist>());
        _playlists.GetOwnerAutoPlaylistsAsync(Owner, Arg.Any<CancellationToken>())
            .Returns(new List<Playlist>());
        _tags.GetByIdAsync(tagId, Arg.Any<CancellationToken>())
            .Returns(new Tag { Name = "Rock", Icon = "i", Color = "c", OwnerId = Owner });
        var diffs = CaptureDiffs();

        var result = await CreateSut(minTracks: 1, minAlbumTracks: 1)
            .SyncOwnerAsync(Owner, TestContext.Current.CancellationToken);

        await _playlists.Received(4).CreateAsync(Arg.Any<Playlist>(), Arg.Any<CancellationToken>());
        await _playlists.Received(1).CreateAsync(
            Arg.Is<Playlist>(p => p.AutoGroupKind == AutoGroupKind.Tag && p.Name == "Rock"),
            Arg.Any<CancellationToken>());
        diffs.Should().HaveCount(4);
        diffs.Should().OnlyContain(d => d.Diff.AddJobIds.Contains(JobOne));
        result.PlaylistsSynced.Should().Be(4);
        result.ItemsAdded.Should().Be(5);
    }

    [Fact]
    public async Task SyncOwnerAsync_reaps_strays_from_existing_playlists()
    {
        GivenGrouping(new AutoPlaylistGroupingResult([], [], [], [], [], []));
        GivenResolutions((FileOne, JobOne));
        var starred = AutoPlaylist();
        starred.IsStarred = true;
        _playlists.GetOwnerAutoPlaylistsAsync(Owner, Arg.Any<CancellationToken>())
            .Returns(new List<Playlist> { starred });
        GivenItems(PlaylistId,
            new PlaylistItemState(ItemId, JobOne, false, false, false, null));
        var diffs = CaptureDiffs();

        var result = await CreateSut().SyncOwnerAsync(Owner, TestContext.Current.CancellationToken);

        await _playlists.DidNotReceive().CreateAsync(
            Arg.Any<Playlist>(), Arg.Any<CancellationToken>());
        diffs.Should().ContainSingle();
        diffs[0].Diff.RemoveItemIds.Should().Equal(ItemId);
        result.Should().Be(new AutoPlaylistSyncResult(1, 0, 0, 1));
    }

    [Fact]
    public async Task SyncOwnerAsync_tag_bucket_below_minimum_skips_create()
    {
        var tagId = Guid.NewGuid();
        var files = new[] { FileOne, FileTwo, Guid.NewGuid() };
        GivenGrouping(new AutoPlaylistGroupingResult(
            [],
            [],
            [new TagGroup(tagId, null, files)],
            [],
            [],
            []));
        GivenResolutions(files.Select(f => (f, (Guid?)Guid.NewGuid())).ToArray());
        _playlists.GetAutoPlaylistAsync(
                Owner, AutoGroupKind.Tag, null, null, tagId, null, null, Arg.Any<CancellationToken>())
            .Returns((Playlist?)null);
        _playlists.GetOwnerAutoPlaylistsAsync(Owner, Arg.Any<CancellationToken>())
            .Returns(new List<Playlist>());

        var result = await CreateSut().SyncOwnerAsync(Owner, TestContext.Current.CancellationToken);

        await _playlists.DidNotReceive().CreateAsync(
            Arg.Any<Playlist>(), Arg.Any<CancellationToken>());
        result.Should().Be(new AutoPlaylistSyncResult(0, 0, 0, 0));
    }

    [Fact]
    public async Task SyncOwnerAsync_tag_bucket_at_minimum_creates()
    {
        var tagId = Guid.NewGuid();
        var files = Enumerable.Range(0, 10).Select(_ => Guid.NewGuid()).ToList();
        GivenGrouping(new AutoPlaylistGroupingResult(
            [],
            [],
            [new TagGroup(tagId, null, files)],
            [],
            [],
            []));
        GivenResolutions(files.Select(f => (f, (Guid?)Guid.NewGuid())).ToArray());
        _playlists.GetAutoPlaylistAsync(
                Owner, AutoGroupKind.Tag, null, null, tagId, null, null, Arg.Any<CancellationToken>())
            .Returns((Playlist?)null);
        _playlists.CreateAsync(Arg.Any<Playlist>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<Playlist>());
        _playlists.GetOwnerAutoPlaylistsAsync(Owner, Arg.Any<CancellationToken>())
            .Returns(new List<Playlist>());
        _tags.GetByIdAsync(tagId, Arg.Any<CancellationToken>())
            .Returns(new Tag { Name = "Rock", Icon = "i", Color = "c", OwnerId = Owner });
        var diffs = CaptureDiffs();

        var result = await CreateSut().SyncOwnerAsync(Owner, TestContext.Current.CancellationToken);

        await _playlists.Received(1).CreateAsync(
            Arg.Is<Playlist>(p => p.AutoGroupKind == AutoGroupKind.Tag && p.AutoTagId == tagId),
            Arg.Any<CancellationToken>());
        diffs.Should().ContainSingle();
        diffs[0].Diff.AddJobIds.Should().HaveCount(10);
        result.PlaylistsSynced.Should().Be(1);
        result.ItemsAdded.Should().Be(10);
    }

    [Fact]
    public async Task SyncOwnerAsync_artist_with_two_tracks_creates_below_the_setting()
    {
        GivenGrouping(new AutoPlaylistGroupingResult(
            [new ArtistGroup("arcane", "Arcane", [FileOne, FileTwo])],
            [],
            [],
            [],
            [],
            []));
        GivenResolutions((FileOne, JobOne), (FileTwo, Guid.NewGuid()));
        _playlists.GetAutoPlaylistAsync(
                Owner, AutoGroupKind.Artist, "arcane", null, null, null, null, Arg.Any<CancellationToken>())
            .Returns((Playlist?)null);
        _playlists.CreateAsync(Arg.Any<Playlist>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<Playlist>());
        _playlists.GetOwnerAutoPlaylistsAsync(Owner, Arg.Any<CancellationToken>())
            .Returns(new List<Playlist>());
        var diffs = CaptureDiffs();

        var result = await CreateSut().SyncOwnerAsync(Owner, TestContext.Current.CancellationToken);

        await _playlists.Received(1).CreateAsync(
            Arg.Is<Playlist>(p => p.AutoGroupKind == AutoGroupKind.Artist),
            Arg.Any<CancellationToken>());
        diffs.Should().ContainSingle();
        diffs[0].Diff.AddJobIds.Should().HaveCount(2).And.Contain(JobOne);
        result.PlaylistsSynced.Should().Be(1);
    }

    [Fact]
    public async Task SyncOwnerAsync_parent_genre_bucket_creates_rollup()
    {
        var parentId = Guid.NewGuid();
        GivenGrouping(new AutoPlaylistGroupingResult(
            [],
            [],
            [],
            [],
            [new ParentGenreGroup(parentId, "Rock", [FileOne, FileTwo])],
            []));
        GivenResolutions((FileOne, JobOne), (FileTwo, Guid.NewGuid()));
        _playlists.GetAutoPlaylistAsync(
                Owner, AutoGroupKind.ParentGenre, null, null, parentId, null, null,
                Arg.Any<CancellationToken>())
            .Returns((Playlist?)null);
        _playlists.CreateAsync(Arg.Any<Playlist>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<Playlist>());
        _playlists.GetOwnerAutoPlaylistsAsync(Owner, Arg.Any<CancellationToken>())
            .Returns(new List<Playlist>());
        var diffs = CaptureDiffs();

        var result = await CreateSut().SyncOwnerAsync(Owner, TestContext.Current.CancellationToken);

        await _playlists.Received(1).CreateAsync(
            Arg.Is<Playlist>(p =>
                p.AutoGroupKind == AutoGroupKind.ParentGenre
                && p.AutoTagId == parentId
                && p.Name == "Rock"),
            Arg.Any<CancellationToken>());
        diffs.Should().ContainSingle();
        diffs[0].Diff.AddJobIds.Should().HaveCount(2);
        result.PlaylistsSynced.Should().Be(1);
        result.ItemsAdded.Should().Be(2);
    }

    [Fact]
    public async Task SyncOwnerAsync_genre_facet_tag_creates_no_playlist()
    {
        var tagId = Guid.NewGuid();
        GivenGrouping(new AutoPlaylistGroupingResult(
            [],
            [],
            [new TagGroup(tagId, TagFacet.Genre, [FileOne])],
            [],
            [],
            []));
        GivenResolutions((FileOne, JobOne));
        _playlists.GetOwnerAutoPlaylistsAsync(Owner, Arg.Any<CancellationToken>())
            .Returns(new List<Playlist>());

        var result = await CreateSut(minTracks: 1).SyncOwnerAsync(Owner, TestContext.Current.CancellationToken);

        await _playlists.DidNotReceive().GetAutoPlaylistAsync(
            Owner, AutoGroupKind.Tag, Arg.Any<string?>(), Arg.Any<string?>(),
            Arg.Any<Guid?>(), Arg.Any<string?>(), Arg.Any<int?>(), Arg.Any<CancellationToken>());
        await _playlists.DidNotReceive().CreateAsync(
            Arg.Any<Playlist>(), Arg.Any<CancellationToken>());
        await _playlists.DidNotReceive().ApplyAutoDiffsAsync(
            Arg.Any<Guid>(),
            Arg.Any<IReadOnlyList<AutoPlaylistDiff>>(),
            Arg.Any<DateTime>(),
            Arg.Any<CancellationToken>());
        result.Should().Be(new AutoPlaylistSyncResult(0, 0, 0, 0));
    }

    [Fact]
    public async Task SyncOwnerAsync_decade_bucket_creates_playlist()
    {
        GivenGrouping(new AutoPlaylistGroupingResult(
            [],
            [],
            [],
            [],
            [],
            [new DecadeGroup(2010, [FileOne])]));
        GivenResolutions((FileOne, JobOne));
        _playlists.GetAutoPlaylistAsync(
                Owner, AutoGroupKind.Decade, null, null, null, null, 2010,
                Arg.Any<CancellationToken>())
            .Returns((Playlist?)null);
        _playlists.CreateAsync(Arg.Any<Playlist>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<Playlist>());
        _playlists.GetOwnerAutoPlaylistsAsync(Owner, Arg.Any<CancellationToken>())
            .Returns(new List<Playlist>());
        var diffs = CaptureDiffs();

        var result = await CreateSut().SyncOwnerAsync(Owner, TestContext.Current.CancellationToken);

        await _playlists.Received(1).CreateAsync(
            Arg.Is<Playlist>(p =>
                p.AutoGroupKind == AutoGroupKind.Decade
                && p.AutoDecade == 2010
                && p.Name == "2010s"),
            Arg.Any<CancellationToken>());
        diffs.Should().ContainSingle();
        diffs[0].Diff.AddJobIds.Should().Equal(JobOne);
        result.PlaylistsSynced.Should().Be(1);
    }

    [Fact]
    public async Task SyncOwnerAsync_dissolves_superseded_genre_playlists()
    {
        var supersededId = Guid.NewGuid();
        GivenGrouping(new AutoPlaylistGroupingResult([], [], [], [], [], []));
        GivenResolutions();
        _playlists.GetSupersededGenrePlaylistIdsAsync(Owner, Arg.Any<CancellationToken>())
            .Returns(new List<Guid> { supersededId });
        _playlists.GetOwnerAutoPlaylistsAsync(Owner, Arg.Any<CancellationToken>())
            .Returns(new List<Playlist>());

        var result = await CreateSut().SyncOwnerAsync(Owner, TestContext.Current.CancellationToken);

        await _playlists.Received(1).SoftDeleteAsync(supersededId, Owner, Arg.Any<CancellationToken>());
        result.Should().Be(new AutoPlaylistSyncResult(0, 0, 0, 0));
    }

    [Fact]
    public async Task SyncOwnerAsync_stable_state_makes_no_item_mutations()
    {
        var jobTwo = Guid.NewGuid();
        GivenGrouping(GroupingWithArtist());
        GivenResolutions((FileOne, JobOne), (FileTwo, jobTwo));
        _playlists.GetAutoPlaylistAsync(
                Owner, AutoGroupKind.Artist, "arcane", null, null, null, null,
                Arg.Any<CancellationToken>())
            .Returns(AutoPlaylist());
        GivenItems(PlaylistId,
            new PlaylistItemState(ItemId, JobOne, false, false, false, null),
            new PlaylistItemState(Guid.NewGuid(), jobTwo, false, false, false, null));
        _playlists.GetOwnerAutoPlaylistsAsync(Owner, Arg.Any<CancellationToken>())
            .Returns(new List<Playlist> { AutoPlaylist() });
        var diffs = CaptureDiffs();

        var result = await CreateSut().SyncOwnerAsync(Owner, TestContext.Current.CancellationToken);

        await _playlists.DidNotReceive().CreateAsync(
            Arg.Any<Playlist>(), Arg.Any<CancellationToken>());
        diffs.Should().ContainSingle();
        diffs[0].Diff.AddJobIds.Should().BeEmpty();
        diffs[0].Diff.ReviveItemIds.Should().BeEmpty();
        diffs[0].Diff.RemoveItemIds.Should().BeEmpty();
        result.Should().Be(new AutoPlaylistSyncResult(1, 0, 0, 0));
    }

    [Fact]
    public async Task SyncOwnerAsync_tombstoned_track_stays_removed()
    {
        var jobTwo = Guid.NewGuid();
        GivenGrouping(GroupingWithArtist());
        GivenResolutions((FileOne, JobOne), (FileTwo, jobTwo));
        _playlists.GetAutoPlaylistAsync(
                Owner, AutoGroupKind.Artist, "arcane", null, null, null, null,
                Arg.Any<CancellationToken>())
            .Returns(AutoPlaylist());
        GivenItems(PlaylistId,
            new PlaylistItemState(ItemId, JobOne, true, true, false, DateTime.UtcNow),
            new PlaylistItemState(Guid.NewGuid(), jobTwo, false, false, false, null));
        _playlists.GetOwnerAutoPlaylistsAsync(Owner, Arg.Any<CancellationToken>())
            .Returns(new List<Playlist> { AutoPlaylist() });
        var diffs = CaptureDiffs();

        var result = await CreateSut().SyncOwnerAsync(Owner, TestContext.Current.CancellationToken);

        diffs.Should().ContainSingle();
        diffs[0].Diff.AddJobIds.Should().BeEmpty();
        diffs[0].Diff.ReviveItemIds.Should().BeEmpty();
        diffs[0].Diff.RemoveItemIds.Should().BeEmpty();
        result.Should().Be(new AutoPlaylistSyncResult(1, 0, 0, 0));
    }

    [Fact]
    public async Task SyncOwnerAsync_rename_replaces_the_old_artist_playlist()
    {
        GivenGrouping(new AutoPlaylistGroupingResult(
            [new ArtistGroup("beta", "Beta", [FileOne, FileTwo])],
            [],
            [],
            [],
            [],
            []));
        GivenResolutions((FileOne, JobOne), (FileTwo, Guid.NewGuid()));
        _playlists.GetAutoPlaylistAsync(
                Owner, Arg.Any<AutoGroupKind>(), Arg.Any<string?>(), Arg.Any<string?>(),
                Arg.Any<Guid?>(), Arg.Any<string?>(), Arg.Any<int?>(), Arg.Any<CancellationToken>())
            .Returns((Playlist?)null);
        _playlists.CreateAsync(Arg.Any<Playlist>(), Arg.Any<CancellationToken>())
            .Returns(call => call.Arg<Playlist>());
        _playlists.GetOwnerAutoPlaylistsAsync(Owner, Arg.Any<CancellationToken>())
            .Returns(new List<Playlist> { AutoPlaylist() });
        GivenItems(PlaylistId,
            new PlaylistItemState(ItemId, JobOne, false, false, false, null));
        var diffs = CaptureDiffs();

        var result = await CreateSut().SyncOwnerAsync(Owner, TestContext.Current.CancellationToken);

        await _playlists.Received(1).CreateAsync(
            Arg.Is<Playlist>(p =>
                p.AutoGroupKind == AutoGroupKind.Artist && p.AutoArtistKey == "beta"),
            Arg.Any<CancellationToken>());
        await _playlists.Received(1).SoftDeleteAsync(PlaylistId, Owner, Arg.Any<CancellationToken>());
        var diff = diffs.Should().ContainSingle().Subject;
        diff.PlaylistId.Should().NotBe(PlaylistId);
        diff.Diff.AddJobIds.Should().HaveCount(2).And.Contain(JobOne);
        result.PlaylistsSynced.Should().Be(1);
        result.ItemsAdded.Should().Be(2);
    }

    [Fact]
    public async Task SyncFileAsync_records_ready_run_on_success()
    {
        GivenGrouping(GroupingWithArtist());
        GivenResolutions((FileOne, JobOne), (FileTwo, Guid.NewGuid()));
        _playlists.GetAutoPlaylistAsync(
                Owner, AutoGroupKind.Artist, "arcane", null, null, null, null, Arg.Any<CancellationToken>())
            .Returns(AutoPlaylist());

        await CreateSut().SyncFileAsync(FileOne, Owner, TestContext.Current.CancellationToken);

        await _playlists.Received(1).AcquireOwnerSyncLockAsync(
            Owner, Arg.Any<CancellationToken>());
        _ownerLock.Disposed.Should().BeTrue();
        await _jobs.Received(1).AddAsync(
            Arg.Is<Job>(j =>
                j.Type == JobType.PlaylistSync
                && j.UserId == Owner
                && j.Status == JobStatus.Ready
                && j.ErrorDetail == null
                && j.StartedAt != null
                && j.CompletedAt != null),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SyncFileAsync_records_failed_run_and_rethrows()
    {
        _grouping.GetGroupingAsync(Owner, Arg.Any<CancellationToken>())
            .Returns(Task.FromException<AutoPlaylistGroupingResult>(
                new InvalidOperationException("boom")));

        var act = () => CreateSut().SyncFileAsync(
            FileOne, Owner, TestContext.Current.CancellationToken);

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("boom");
        await _playlists.Received(1).AcquireOwnerSyncLockAsync(
            Owner, Arg.Any<CancellationToken>());
        _ownerLock.Disposed.Should().BeTrue();
        await _jobs.Received(1).AddAsync(
            Arg.Is<Job>(j =>
                j.Type == JobType.PlaylistSync
                && j.UserId == Owner
                && j.Status == JobStatus.Failed
                && j.ErrorDetail == "boom"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SyncOwnerAsync_records_ready_run_on_success()
    {
        GivenGrouping(GroupingWithArtist());
        GivenResolutions((FileOne, JobOne), (FileTwo, Guid.NewGuid()));
        _playlists.GetAutoPlaylistAsync(
                Owner, AutoGroupKind.Artist, "arcane", null, null, null, null, Arg.Any<CancellationToken>())
            .Returns(AutoPlaylist());
        _playlists.GetOwnerAutoPlaylistsAsync(Owner, Arg.Any<CancellationToken>())
            .Returns(new List<Playlist> { AutoPlaylist() });

        await CreateSut().SyncOwnerAsync(Owner, TestContext.Current.CancellationToken);

        await _playlists.Received(1).AcquireOwnerSyncLockAsync(
            Owner, Arg.Any<CancellationToken>());
        _ownerLock.Disposed.Should().BeTrue();
        await _jobs.Received(1).AddAsync(
            Arg.Is<Job>(j =>
                j.Type == JobType.PlaylistSync
                && j.UserId == Owner
                && j.Status == JobStatus.Ready),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SyncOwnerAsync_records_failed_run_and_rethrows()
    {
        _grouping.GetGroupingAsync(Owner, Arg.Any<CancellationToken>())
            .Returns(Task.FromException<AutoPlaylistGroupingResult>(
                new InvalidOperationException("boom")));

        var act = () => CreateSut().SyncOwnerAsync(
            Owner, TestContext.Current.CancellationToken);

        await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("boom");
        await _playlists.Received(1).AcquireOwnerSyncLockAsync(
            Owner, Arg.Any<CancellationToken>());
        _ownerLock.Disposed.Should().BeTrue();
        await _jobs.Received(1).AddAsync(
            Arg.Is<Job>(j =>
                j.Status == JobStatus.Failed && j.ErrorDetail == "boom"),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SyncFileAsync_acquires_owner_lock_before_reading_grouping()
    {
        var lockAcquired = false;
        var groupingReadAfterLock = false;

        _playlists.AcquireOwnerSyncLockAsync(Owner, Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                lockAcquired = true;
                return Task.FromResult<IAsyncDisposable>(_ownerLock);
            });
        _grouping.GetGroupingAsync(Owner, Arg.Any<CancellationToken>())
            .Returns(_ =>
            {
                groupingReadAfterLock = lockAcquired;
                return Task.FromResult(GroupingWithArtist());
            });
        GivenResolutions();

        await CreateSut().SyncFileAsync(FileOne, Owner, TestContext.Current.CancellationToken);

        groupingReadAfterLock.Should().BeTrue();
        _ownerLock.Disposed.Should().BeTrue();
    }

    [Fact]
    public async Task SyncFileAsync_bounds_overlong_album_name_without_merging_keys()
    {
        var artist = new string('a', 130);
        var album = new string('b', 130);
        GivenGrouping(new AutoPlaylistGroupingResult(
            [],
            [new AlbumGroup("aaa", "bbb", artist, album, new HashSet<string> { "aaa" }, [FileOne])],
            [],
            [],
            [],
            []));
        GivenResolutions((FileOne, JobOne));
        _playlists.GetAutoPlaylistAsync(
                Owner, AutoGroupKind.Album, "aaa", "bbb", null, null, null,
                Arg.Any<CancellationToken>())
            .Returns((Playlist?)null);
        Playlist? created = null;
        _playlists.CreateAsync(Arg.Any<Playlist>(), Arg.Any<CancellationToken>())
            .Returns(call => created = call.Arg<Playlist>());
        var diffs = CaptureDiffs();

        await CreateSut(minAlbumTracks: 1).SyncFileAsync(FileOne, Owner, TestContext.Current.CancellationToken);

        created.Should().NotBeNull();
        created.Name.Length.Should().BeLessThanOrEqualTo(255);
        created.AutoArtistKey.Should().Be("aaa");
        created.AutoAlbumKey.Should().Be("bbb");
        diffs.Should().ContainSingle();
        diffs[0].Diff.AddJobIds.Should().Equal(JobOne);
    }

    [Fact]
    public async Task SyncFileAsync_telemetry_failure_does_not_fail_sync()
    {
        GivenGrouping(GroupingWithArtist());
        GivenResolutions((FileOne, JobOne), (FileTwo, Guid.NewGuid()));
        _playlists.GetAutoPlaylistAsync(
                Owner, AutoGroupKind.Artist, "arcane", null, null, null, null, Arg.Any<CancellationToken>())
            .Returns(AutoPlaylist());
        _jobs.AddAsync(Arg.Any<Job>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromException<Job>(new InvalidOperationException("telemetry down")));

        var result = await CreateSut().SyncFileAsync(FileOne, Owner, TestContext.Current.CancellationToken);

        result.Should().NotBeNull();
    }

    private sealed class RecordingAsyncDisposable : IAsyncDisposable
    {
        public bool Disposed { get; private set; }

        public ValueTask DisposeAsync()
        {
            Disposed = true;
            return ValueTask.CompletedTask;
        }
    }
}