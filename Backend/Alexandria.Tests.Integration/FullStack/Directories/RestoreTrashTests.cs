using System.Net;
using System.Net.Http.Json;
using Alexandria.Common;
using Alexandria.Data.Context;
using Alexandria.Data.Models;
using Alexandria.Dto.Trash;
using Alexandria.Tests.Common.Builders;
using Alexandria.Tests.Common.Fixtures;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using Directory = Alexandria.Data.Models.Directory;
using File = Alexandria.Data.Models.File;

namespace Alexandria.Tests.Integration.FullStack.Directories;

/// <summary>
/// What was deleted together comes back together, nothing live is left inside a deleted folder, and
/// a taken name is numbered.
/// </summary>
public class RestoreTrashTests(AlexandriaFixture fixture) : FullStackTestBase(fixture)
{
    private const string Route = "/api/trash/restore";

    // Whole seconds, because Postgres rounds to microseconds and .NET doesn't.
    private static readonly DateTime Now =
        new(DateTime.UtcNow.Ticks / TimeSpan.TicksPerSecond * TimeSpan.TicksPerSecond, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Task<Directory> FolderAsync(string name, Guid? parentId = null, DateTime? deletedAt = null) =>
        SeedDirectoryAsync(parentId, b => b.WithName(name).WithDeletedAt(deletedAt));

    private Task<File> FileAsync(string name, Guid? folderId = null, DateTime? deletedAt = null) =>
        SeedFileWithVersionAsync(
            f => f.WithName(name).WithDirectory(folderId).WithDeletedAt(deletedAt),
            v => v.WithDeletedAt(deletedAt));

    private async Task<T> DbAsync<T>(Func<AlexandriaDbContext, Task<T>> query)
    {
        using var scope = Factory.Services.CreateScope();

        return await query(scope.ServiceProvider.GetRequiredService<AlexandriaDbContext>());
    }

    private async Task<List<RestoredItemDto>> RestoreAsync(Guid[]? folders = null, Guid[]? files = null)
    {
        var response = await Auth.PostAsJsonAsync(Route,
            new { directoryIds = folders ?? [], fileIds = files ?? [] }, Ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));

        return (await response.Content.ReadFromJsonAsync<List<RestoredItemDto>>(Ct))!;
    }

    private async Task DeleteAsync(string route, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Delete, route) { Content = JsonContent.Create(body) };

        (await Auth.SendAsync(request, Ct)).EnsureSuccessStatusCode();
    }

    /// <summary>Live files and folders as paths, so a hidden item shows up as missing its place.</summary>
    private async Task<List<string>> LivePathsAsync()
    {
        var folders = await DbAsync(db => db.Directories.AsNoTracking().ToDictionaryAsync(d => d.Id, Ct));
        var files = await DbAsync(db => db.Files.AsNoTracking().Where(f => f.DeletedAt == null).ToListAsync(Ct));

        string PathOf(Guid? folderId)
        {
            if (folderId is not { } id) return string.Empty;

            var folder = folders[id];
            var name = folder.DeletedAt is null ? folder.Name : $"[deleted {folder.Name}]";

            return $"{PathOf(folder.ParentId)}{name}/";
        }

        return folders.Values.Where(d => d.DeletedAt is null).Select(d => PathOf(d.Id))
            .Concat(files.Select(f => PathOf(f.DirectoryId) + f.Name))
            .ToList();
    }

    [Fact]
    public async Task Restore_fileInADeletedFolder_bringsItsFoldersBackWithoutTheRest()
    {
        var music = await FolderAsync("Music", deletedAt: Now);
        var album = await FolderAsync("Album", music.Id, Now);
        await FolderAsync("Scans", album.Id, Now);
        var song = await FileAsync("01.flac", album.Id, Now);
        await FileAsync("02.flac", album.Id, Now);

        var restored = await RestoreAsync(files: [song.Id]);

        (await LivePathsAsync()).Should().BeEquivalentTo("Music/", "Music/Album/", "Music/Album/01.flac");
        var item = restored.Should().ContainSingle().Subject;
        item.Name.Should().Be("01.flac");
        item.Location.Select(p => p.Name).Should().Equal("Music", "Album");
    }

    [Fact]
    public async Task Restore_subfolderOfADeletedFolder_bringsItsContentsAndTheFolderAbove()
    {
        var music = await FolderAsync("Music", deletedAt: Now);
        var album = await FolderAsync("Album", music.Id, Now);
        await FileAsync("01.flac", album.Id, Now);
        await FileAsync("playlist.m3u", music.Id, Now);

        await RestoreAsync(folders: [album.Id]);

        (await LivePathsAsync()).Should().BeEquivalentTo("Music/", "Music/Album/", "Music/Album/01.flac");
    }

    [Fact]
    public async Task Restore_folderDeletedThroughTheApi_leavesWhatWasDeletedEarlier()
    {
        var photos = await FolderAsync("Photos");
        var bad = await FileAsync("bad shot.jpg", photos.Id);
        await FileAsync("good shot.jpg", photos.Id);
        await DeleteAsync("/api/files", new { ids = new[] { bad.Id } });
        await DeleteAsync($"/api/directories/{photos.Id}", new { force = true });

        await RestoreAsync(folders: [photos.Id]);

        (await LivePathsAsync()).Should().BeEquivalentTo("Photos/", "Photos/good shot.jpg");
        (await DbAsync(db => db.FileVersions.CountAsync(v => v.DeletedAt == null, Ct))).Should().Be(1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Restore_file_leavesVersionsDeletedEarlierInTheTrash(bool withItsFolder)
    {
        var folder = await FolderAsync("Notes from work");
        var file = await FileAsync("plan.md", folder.Id);
        var oldVersionId = await AddVersionAsync(file.Id, number: 2);
        (await Auth.DeleteAsync($"/api/files/versions/{oldVersionId}", Ct)).EnsureSuccessStatusCode();

        if (withItsFolder) await DeleteAsync($"/api/directories/{folder.Id}", new { force = true });
        else await DeleteAsync("/api/files", new { ids = new[] { file.Id } });

        if (withItsFolder) await RestoreAsync(folders: [folder.Id]);
        else await RestoreAsync(files: [file.Id]);

        var live = await DbAsync(db => db.FileVersions
            .Where(v => v.DeletedAt == null).Select(v => v.Id).ToListAsync(Ct));
        live.Should().Equal(file.CurrentVersionId!.Value);
    }

    [Fact]
    public async Task Restore_fileTrashedByDeletingItsLastVersion_hasItsContentAgain()
    {
        var file = await FileAsync("plan.md");
        (await Auth.DeleteAsync($"/api/files/versions/{file.CurrentVersionId}", Ct)).EnsureSuccessStatusCode();

        await RestoreAsync(files: [file.Id]);

        (await LivePathsAsync()).Should().Equal("plan.md");
        (await DbAsync(db => db.FileVersions.AnyAsync(v => v.Id == file.CurrentVersionId && v.DeletedAt == null, Ct)))
            .Should().BeTrue();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Restore_afterTheCleanupMarkedTheContent_makesItUsableAtOnce(bool asSingleVersion)
    {
        var file = await FileAsync("plan.md", deletedAt: Now);
        await FileAsync("still deleted.md", deletedAt: Now);
        await DbAsync(async db =>
        {
            db.Add(new SignedUrl
            {
                Id = Guid.NewGuid(),
                FileId = file.Id,
                Token = "link",
                CreatorId = UserId,
                ExpiresAt = DateTime.UtcNow.AddDays(7),
                CreatedAt = DateTime.UtcNow,
            });
            await db.SaveChangesAsync(Ct);

            return await db.ContentObjects.ExecuteUpdateAsync(s => s.SetProperty(c => c.OrphanedAt, Now), Ct);
        });

        if (asSingleVersion)
            (await Auth.PatchAsync($"/api/files/versions/restore/{file.CurrentVersionId}", null, Ct))
                .EnsureSuccessStatusCode();
        else await RestoreAsync(files: [file.Id]);

        (await Auth.GetAsync("/api/share/link", Ct)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await DbAsync(db => db.FileVersions.Where(v => v.ContentObject.OrphanedAt != null)
            .Select(v => v.File.Name).ToListAsync(Ct))).Should().Equal("still deleted.md");
    }

    [Fact]
    public async Task Restore_ontoTakenNames_numbersThemAndSaysSo()
    {
        await FolderAsync("Music");
        await FileAsync("ideas.md");
        var folder = await FolderAsync("Music", deletedAt: Now);
        await FileAsync("01.flac", folder.Id, Now);
        var file = await FileAsync("Ideas.md", deletedAt: Now);

        var restored = await RestoreAsync([folder.Id], [file.Id]);

        restored.Select(r => (r.Id, r.Name)).Should()
            .BeEquivalentTo([(folder.Id, "Music (2)"), (file.Id, "Ideas (2).md")]);
        (await LivePathsAsync()).Should().BeEquivalentTo(
            "Music/", "ideas.md", "Music (2)/", "Music (2)/01.flac", "Ideas (2).md");
    }

    [Fact]
    public async Task Restore_fileWhoseDeletedFolderHasALiveNamesake_reportsTheNumberedFolder()
    {
        await FolderAsync("Music");
        var deleted = await FolderAsync("Music", deletedAt: Now);
        var song = await FileAsync("01.flac", deleted.Id, Now);

        var restored = await RestoreAsync(files: [song.Id]);

        restored.Single().Location.Select(p => p.Name).Should().Equal("Music (2)");
        (await LivePathsAsync()).Should().BeEquivalentTo("Music/", "Music (2)/", "Music (2)/01.flac");
    }

    [Fact]
    public async Task Restore_severalNamesakesAtOnce_theLastDeletedKeepsTheName()
    {
        var older = await FolderAsync("Music", deletedAt: Now.AddDays(-2));
        var newer = await FolderAsync("Music", deletedAt: Now.AddDays(-1));
        var olderFile = await FileAsync("Ideas.md", deletedAt: Now.AddDays(-2));
        var newerFile = await FileAsync("Ideas.md", deletedAt: Now.AddDays(-1));

        var restored = await RestoreAsync([older.Id, newer.Id], [olderFile.Id, newerFile.Id]);

        restored.ToDictionary(r => r.Id, r => r.Name).Should().BeEquivalentTo(new Dictionary<Guid, string>
        {
            [newer.Id] = "Music",
            [older.Id] = "Music (2)",
            [newerFile.Id] = "Ideas.md",
            [olderFile.Id] = "Ideas (2).md"
        });
    }

    [Fact]
    public async Task Restore_folderAndNamesakesDeletedEarlierInsideIt_numbersTheEarlierOnes()
    {
        var work = await FolderAsync("Work", deletedAt: Now);
        await FolderAsync("Drafts", work.Id, Now);
        await FileAsync("plan.md", work.Id, Now);
        var earlierFolder = await FolderAsync("Drafts", work.Id, Now.AddDays(-1));
        var earlierFile = await FileAsync("plan.md", work.Id, Now.AddDays(-1));

        await RestoreAsync([work.Id, earlierFolder.Id], [earlierFile.Id]);

        (await LivePathsAsync()).Should().BeEquivalentTo(
            "Work/", "Work/Drafts/", "Work/plan.md", "Work/Drafts (2)/", "Work/plan (2).md");
    }

    [Fact]
    public async Task Restore_folderThatHeldTwoFilesWithOneName_keepsBothAsTheyWere()
    {
        var music = await FolderAsync("Music", deletedAt: Now);
        var first = await FileAsync("Undefeatable.mp3", music.Id, Now);
        await FileAsync("Undefeatable.mp3", music.Id, Now);

        // Choosing one of them along with the folder must not make a difference.
        var restored = await RestoreAsync([music.Id], [first.Id]);

        restored.Should().HaveCount(2);
        (await LivePathsAsync()).Should().BeEquivalentTo(
            "Music/", "Music/Undefeatable.mp3", "Music/Undefeatable.mp3");
    }

    [Fact]
    public async Task Restore_twoFilesOfOneDeletedFolderAtOnce_landInTheSameFolder()
    {
        await FolderAsync("Music");
        var music = await FolderAsync("Music", deletedAt: Now);
        var files = new List<File>();
        for (var i = 1; i <= 4; i++) files.Add(await FileAsync($"0{i}.flac", music.Id, Now));

        await Task.WhenAll(files.Select(f => RestoreAsync(files: [f.Id])));

        (await LivePathsAsync()).Should().BeEquivalentTo("Music/", "Music (2)/",
            "Music (2)/01.flac", "Music (2)/02.flac", "Music (2)/03.flac", "Music (2)/04.flac");
    }

    [Theory]
    [InlineData(true, HttpStatusCode.OK)]
    [InlineData(false, HttpStatusCode.Conflict)]
    public async Task DeleteFolder_whileAFileIsRestoredIntoIt_neverHidesTheFile(bool force, HttpStatusCode expected)
    {
        var folder = await FolderAsync("Work");
        var file = await FileAsync("plan.md", folder.Id, Now);

        using var scope = Factory.Services.CreateScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        await unitOfWork.BeginTransactionAsync(Ct);
        await unitOfWork.Directories.RestoreFromTrashAsync(new TrashSelection { FileIds = [file.Id] }, UserId, Ct);

        using var request = new HttpRequestMessage(HttpMethod.Delete, $"/api/directories/{folder.Id}");
        request.Content = JsonContent.Create(new { force });
        var deleting = Auth.SendAsync(request, Ct);
        await WaitUntilARequestIsBlockedAsync();
        await unitOfWork.CommitAsync(Ct);

        (await deleting).StatusCode.Should().Be(expected);
        string[] live = force ? [] : ["Work/", "Work/plan.md"];
        (await LivePathsAsync()).Should().BeEquivalentTo(live);
    }

    private async Task WaitUntilARequestIsBlockedAsync()
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            var blocked = await DbAsync(db => db.Database
                .SqlQuery<int>($"""SELECT COUNT(*)::int AS "Value" FROM pg_locks WHERE NOT granted""").SingleAsync(Ct));
            if (blocked > 0) return;

            await Task.Delay(50, Ct);
        }

        Assert.Fail("The delete never waited for the restore.");
    }

    [Fact]
    public async Task Restore_itemsThatCantComeBack_areLeftOutOfTheAnswer()
    {
        var file = await FileAsync("mine.txt", deletedAt: Now);
        var live = await FileAsync("live.txt");
        var liveFolder = await FolderAsync("Live");
        var expired = await FolderAsync("Expired", deletedAt: Now.AddDays(-31));
        var (_, otherUserId) = await CreateOtherUserAsync();
        var foreign = await SeedDirectoryAsync(configure: b => b.WithOwner(otherUserId).WithDeletedAt(Now));

        var restored = await RestoreAsync([expired.Id, foreign.Id, liveFolder.Id], [file.Id, live.Id]);

        restored.Select(r => r.Id).Should().Equal(file.Id);
        (await DbAsync(db => db.Directories.Where(d => d.DeletedAt == null).Select(d => d.Id).ToListAsync(Ct)))
            .Should().Equal(liveFolder.Id);
    }

    [Fact]
    public async Task RestoreVersion_ofAFileInADeletedFolder_makesItActiveAndReachable()
    {
        var work = await FolderAsync("Work");
        var file = await FileAsync("plan.md", work.Id);
        var versionId = await AddVersionAsync(file.Id, number: 2);
        (await Auth.DeleteAsync($"/api/files/versions/{versionId}", Ct)).EnsureSuccessStatusCode();
        await DeleteAsync($"/api/directories/{work.Id}", new { force = true });
        await FolderAsync("Work");

        var response = await Auth.PatchAsJsonAsync($"/api/files/versions/restore/{versionId}", new { }, Ct);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await LivePathsAsync()).Should().BeEquivalentTo("Work/", "Work (2)/", "Work (2)/plan.md");
        (await DbAsync(db => db.Files.Where(f => f.Id == file.Id).Select(f => f.CurrentVersionId).SingleAsync(Ct)))
            .Should().Be(versionId);
    }

    [Fact]
    public async Task RestoreVersion_pastThe30Days_isNotFound()
    {
        var file = await FileAsync("plan.md");
        var versionId = await AddVersionAsync(file.Id, number: 2, deletedAt: Now.AddDays(-31));

        var response = await Auth.PatchAsJsonAsync($"/api/files/versions/restore/{versionId}", new { }, Ct);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(-1)]
    public async Task ActivateVersion_makesItCurrentAndLive(int? deletedDaysAgo)
    {
        var file = await FileAsync("plan.md");
        DateTime? deletedAt = deletedDaysAgo is { } days ? Now.AddDays(days) : null;
        var versionId = await AddVersionAsync(file.Id, number: 2, deletedAt);

        var response = await Auth.PatchAsJsonAsync("/api/files/versions", new { fileId = file.Id, versionId }, Ct);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await DbAsync(db => db.Files.Where(f => f.Id == file.Id)
                .Select(f => new { f.CurrentVersionId, f.CurrentVersion.DeletedAt }).SingleAsync(Ct)))
            .Should().BeEquivalentTo(new { CurrentVersionId = versionId, DeletedAt = (DateTime?)null });
    }

    [Fact]
    public async Task ActivateVersion_deletedPastThe30Days_isNotFound()
    {
        var file = await FileAsync("plan.md");
        var versionId = await AddVersionAsync(file.Id, number: 2, deletedAt: Now.AddDays(-31));

        var response = await Auth.PatchAsJsonAsync("/api/files/versions", new { fileId = file.Id, versionId }, Ct);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await DbAsync(db => db.Files.Where(f => f.Id == file.Id).Select(f => f.CurrentVersionId).SingleAsync(Ct)))
            .Should().Be(file.CurrentVersionId);
    }

    [Theory]
    [InlineData("""{"directoryIds":[],"fileIds":[]}""")]
    [InlineData("""{"directoryIds":null,"fileIds":null}""")]
    [InlineData("{}")]
    [InlineData("""{"fileIds":["7b0f3f0e-4c0f-4f1e-9d55-0a4d6d3f7c11","7b0f3f0e-4c0f-4f1e-9d55-0a4d6d3f7c11"]}""")]
    [InlineData("""{"directoryIds":["7b0f3f0e-4c0f-4f1e-9d55-0a4d6d3f7c11","7b0f3f0e-4c0f-4f1e-9d55-0a4d6d3f7c11"]}""")]
    public async Task Restore_nothingChosenOrChosenTwice_isBadRequest(string json)
    {
        using var body = new StringContent(json, System.Text.Encoding.UTF8, "application/json");

        (await Auth.PostAsync(Route, body, Ct)).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Restore_signedOut_isUnauthorized()
    {
        var response = await Anon.PostAsJsonAsync(Route, new { fileIds = new[] { Guid.NewGuid() } }, Ct);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    private Task<Guid> AddVersionAsync(Guid fileId, int number, DateTime? deletedAt = null) =>
        DbAsync(async db =>
        {
            ContentObject content = new ContentObjectBuilder().Build();
            var version = new FileVersionBuilder()
                .WithContentObject(content)
                .WithCreatedBy(UserId)
                .WithVersionNumber(number)
                .WithDeletedAt(deletedAt)
                .Build();
            version.FileId = fileId;

            db.ContentObjects.Add(content);
            db.FileVersions.Add(version);
            await db.SaveChangesAsync(Ct);

            return version.Id;
        });
}
