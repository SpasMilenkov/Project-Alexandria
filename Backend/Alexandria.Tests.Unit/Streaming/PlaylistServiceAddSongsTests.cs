using Alexandria.Common.Exceptions.Playlists;
using Alexandria.Common.Playlists;
using Alexandria.Common.Repositories;
using Alexandria.Dto.Directories;
using Alexandria.Dto.Files.Streaming.Playlist;
using AwesomeAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using PlaylistService = Alexandria.Services.Streaming.Playlists.PlaylistService;

namespace Alexandria.Tests.Unit.Streaming;

public class PlaylistServiceAddSongsTests
{
    private static readonly Guid Owner = Guid.NewGuid();
    private static readonly Guid PlaylistId = Guid.NewGuid();

    private readonly IPlaylistRepository _playlists = Substitute.For<IPlaylistRepository>();
    private readonly ITranspilationJobRepository _jobs = Substitute.For<ITranspilationJobRepository>();
    private readonly IDirectoryRepository _directories = Substitute.For<IDirectoryRepository>();

    private readonly List<PlaylistSongRow> _rows = [];
    private readonly List<DirectoryTreeNode> _folders = [];
    private readonly List<PlaylistSong> _added = [];

    public PlaylistServiceAddSongsTests()
    {
        _jobs.GetPlaylistSongRowsAsync(default, default!, default!, default).ReturnsForAnyArgs(_rows);
        _directories.GetSubtreeAsync(default!, default).ReturnsForAnyArgs(_folders);

        _playlists.IsOwnerAsync(PlaylistId, Owner, Arg.Any<CancellationToken>()).Returns(true);
        _playlists.AddSongsAsync(default, default!, default, default).ReturnsForAnyArgs(call =>
        {
            var songs = call.Arg<IReadOnlyCollection<PlaylistSong>>();
            _added.AddRange(songs);

            return songs.Count;
        });
    }

    [Fact]
    public async Task AddSongsAsync_folder_ordersByFolderThenFileNameWithNumbersInOrder()
    {
        var root = AddFolder("Artist");
        var second = AddFolder("Album 10", root);
        var first = AddFolder("Album 2", root);

        var expected = new[]
        {
            AddSong("intro.mp3", root),
            AddSong("2 - b.mp3", first),
            AddSong("10 - a.mp3", first),
            AddSong("1 - a.mp3", second),
        };
        _rows.Reverse();

        await AddSongsAsync([], [root]);

        _added.Select(s => s.FileId).Should().Equal(expected);
    }

    [Fact]
    public async Task AddSongsAsync_pickedFiles_keepTheirOrderAheadOfFolderSongs()
    {
        var folder = AddFolder("Album");
        var fromFolder = AddSong("a.mp3", folder);
        var first = AddSong("z.mp3", null);
        var second = AddSong("b.mp3", null);

        await AddSongsAsync([first, second, first], [folder]);

        _added.Select(s => s.FileId).Should().Equal(first, second, fromFolder);
    }

    [Fact]
    public async Task AddSongsAsync_currentVersionTranscoded_picksItOverALaterOne()
    {
        var fileId = Guid.NewGuid();
        var currentVersion = Guid.NewGuid();
        var currentJob = Guid.NewGuid();
        _rows.Add(new PlaylistSongRow
        {
            FileId = fileId,
            FileName = "song.mp3",
            CurrentVersionId = currentVersion,
            Transcodes =
            [
                new PlaylistJobCandidate(Guid.NewGuid(), Guid.NewGuid(), DateTime.UtcNow),
                new PlaylistJobCandidate(currentJob, currentVersion, DateTime.UtcNow.AddDays(-1)),
            ],
        });

        await AddSongsAsync([fileId], []);

        _added.Should().ContainSingle().Which.TranspilationJobId.Should().Be(currentJob);
    }

    [Fact]
    public async Task AddSongsAsync_someSongsWithoutATranscode_countsThemAsNotReady()
    {
        var ready = AddSong("ready.mp3", null);
        var waiting = AddSong("waiting.mp3", null, isReady: false);

        var result = await AddSongsAsync([ready, waiting], []);

        _added.Select(s => s.FileId).Should().Equal(ready);
        result.NotReadyCount.Should().Be(1);
    }

    [Fact]
    public async Task AddSongsAsync_nothingPlayable_saysWhy()
    {
        var empty = () => AddSongsAsync([Guid.NewGuid()], []);
        await empty.Should().ThrowAsync<NoSongsSelectedException>();

        var waiting = AddSong("waiting.mp3", null, isReady: false);
        var notReady = () => AddSongsAsync([waiting], []);
        await notReady.Should().ThrowAsync<SongsNotReadyException>();
    }

    [Fact]
    public async Task AddSongsAsync_moreSongsThanTheLimit_isRefused()
    {
        var folder = AddFolder("Everything");
        for (var i = 0; i <= PlaylistLimits.MaxSongsPerRequest; i++) AddSong($"{i}.mp3", folder);

        var act = () => AddSongsAsync([], [folder]);

        await act.Should().ThrowAsync<TooManySongsException>();
    }

    [Fact]
    public async Task AddSongsAsync_pickedSubfolder_isWalkedFromItselfDown()
    {
        // The picked folder's own parent is not part of the selection
        var picked = AddFolder("Album", Guid.NewGuid());
        var disc = AddFolder("Disc 1", picked);
        var below = AddSong("a.mp3", disc);
        var own = AddSong("b.mp3", picked);

        await AddSongsAsync([], [picked]);

        _added.Select(s => s.FileId).Should().Equal(own, below);
    }

    private PlaylistService CreateSut() => new(
        _playlists, _jobs, _directories, NullLogger<PlaylistService>.Instance);

    private Task<AddPlaylistSongsResult> AddSongsAsync(Guid[] fileIds, Guid[] directoryIds) =>
        CreateSut().AddSongsAsync(
            PlaylistId,
            new PlaylistSongSelection { FileIds = fileIds, DirectoryIds = directoryIds },
            Owner, TestContext.Current.CancellationToken);

    private Guid AddFolder(string name, Guid? parentId = null)
    {
        var id = Guid.NewGuid();
        _folders.Add(new DirectoryTreeNode { Id = id, ParentId = parentId, Name = name });

        return id;
    }

    private Guid AddSong(string name, Guid? directoryId, bool isReady = true)
    {
        var versionId = Guid.NewGuid();
        PlaylistJobCandidate[] transcodes = [];
        if (isReady) transcodes = [new PlaylistJobCandidate(Guid.NewGuid(), versionId, DateTime.UtcNow)];

        var row = new PlaylistSongRow
        {
            FileId = Guid.NewGuid(),
            FileName = name,
            DirectoryId = directoryId,
            CurrentVersionId = versionId,
            Transcodes = transcodes,
        };
        _rows.Add(row);

        return row.FileId;
    }
}
