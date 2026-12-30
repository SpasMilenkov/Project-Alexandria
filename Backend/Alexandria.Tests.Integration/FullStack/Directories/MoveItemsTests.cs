using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Alexandria.Common;
using Alexandria.Data.Context;
using Alexandria.Data.Models.Enumerators;
using Alexandria.Dto.Moves;
using Alexandria.Tests.Common.Fixtures;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using Directory = Alexandria.Data.Models.Directory;
using File = Alexandria.Data.Models.File;

namespace Alexandria.Tests.Integration.FullStack.Directories;

/// <summary>
/// A move never lands in a deleted folder, never leaves two items with one name, and keeps what is
/// inside a moved folder where it was.
/// </summary>
public class MoveItemsTests(AlexandriaFixture fixture) : FullStackTestBase(fixture)
{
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

    private Task<HttpResponseMessage> PostFoldersAsync(Guid? destinationId, params Guid[] ids) =>
        Auth.PostAsJsonAsync("/api/directories/move", new { directoryIds = ids, destinationId }, Ct);

    private Task<HttpResponseMessage> PostFilesAsync(Guid? destinationId, params Guid[] ids) =>
        Auth.PostAsJsonAsync("/api/files/move", new { fileIds = ids, destinationId }, Ct);

    private static async Task<List<RenamedItemDto>> RenamedAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync(Ct);
        response.StatusCode.Should().Be(HttpStatusCode.OK, body);

        return JsonDocument.Parse(body).RootElement.GetProperty("renamed")
            .Deserialize<List<RenamedItemDto>>(JsonSerializerOptions.Web)!;
    }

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

    private async Task WaitUntilBlockedAsync(int requests = 1)
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            var blocked = await DbAsync(db => db.Database
                .SqlQuery<int>($"""SELECT COUNT(*)::int AS "Value" FROM pg_locks WHERE NOT granted""").SingleAsync(Ct));
            if (blocked >= requests) return;

            await Task.Delay(50, Ct);
        }

        Assert.Fail($"Expected {requests} request(s) to be waiting for a lock.");
    }

    private Task<HttpResponseMessage> RenameFolderAsync(Guid id, string name) =>
        Auth.PatchAsJsonAsync($"/api/directories/{id}", new { name }, Ct);

    private Task<HttpResponseMessage> RenameNoteAsync(Guid id, string title) =>
        Auth.PatchAsJsonAsync($"/api/notes/{id}/name", new { title }, Ct);

    [Fact]
    public async Task Move_intoADeletedFolder_isRefused()
    {
        var bin = await FolderAsync("Bin", deletedAt: DateTime.UtcNow);
        var folder = await FolderAsync("Work");
        var file = await FileAsync("plan.md");

        (await PostFoldersAsync(bin.Id, folder.Id)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await PostFilesAsync(bin.Id, file.Id)).StatusCode.Should().Be(HttpStatusCode.NotFound);

        (await LivePathsAsync()).Should().BeEquivalentTo("Work/", "plan.md");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Move_whileTheDestinationIsBeingDeleted_waitsAndIsRefused(bool movesFolder)
    {
        var destination = await FolderAsync("Old");
        var folder = await FolderAsync("Work");
        var file = await FileAsync("plan.md");

        using var scope = Factory.Services.CreateScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        await unitOfWork.BeginTransactionAsync(Ct);
        await unitOfWork.Locks.LockTreeAsync(UserId, Ct);
        await unitOfWork.Directories.DeleteDirectoryTreeAsync(destination.Id, UserId, Ct);

        var moving = movesFolder
            ? PostFoldersAsync(destination.Id, folder.Id)
            : PostFilesAsync(destination.Id, file.Id);
        await WaitUntilBlockedAsync();
        await unitOfWork.CommitAsync(Ct);

        (await moving).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await LivePathsAsync()).Should().BeEquivalentTo("Work/", "plan.md");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Move_whileTheItemIsBeingRenamed_keepsTheNewName(bool movesFolder)
    {
        var archive = await FolderAsync("Archive");
        var folder = await FolderAsync("Work");
        var note = await FileAsync("Untitled.md");

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AlexandriaDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync(Ct);

        // Holding the row stops the rename halfway, so the move starts before it has finished.
        if (movesFolder)
            await db.Database.ExecuteSqlAsync(
                $"""SELECT 1 FROM "Directories" WHERE "Id" = {folder.Id} FOR UPDATE""", Ct);
        else
            await db.Database.ExecuteSqlAsync(
                $"""SELECT 1 FROM "Files" WHERE "Id" = {note.Id} FOR UPDATE""", Ct);

        var renaming = movesFolder ? RenameFolderAsync(folder.Id, "Projects") : RenameNoteAsync(note.Id, "Trip");
        await WaitUntilBlockedAsync();
        var moving = movesFolder ? PostFoldersAsync(archive.Id, folder.Id) : PostFilesAsync(archive.Id, note.Id);
        await WaitUntilBlockedAsync(requests: 2);
        await transaction.CommitAsync(Ct);

        (await renaming).StatusCode.Should().Be(HttpStatusCode.OK);
        (await moving).StatusCode.Should().Be(HttpStatusCode.OK);
        (await LivePathsAsync()).Should().Contain(movesFolder ? "Archive/Projects/" : "Archive/Trip.md");
    }

    [Fact]
    public async Task RenameFolder_whileItIsBeingMoved_staysInItsNewPlace()
    {
        var archive = await FolderAsync("Archive");
        var folder = await FolderAsync("Work");

        using var scope = Factory.Services.CreateScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        await unitOfWork.BeginTransactionAsync(Ct);
        await unitOfWork.Locks.LockTreeAsync(UserId, Ct);
        await unitOfWork.Directories.MoveDirectoriesAsync([folder.Id], archive.Id, UserId, ct: Ct);

        var renaming = RenameFolderAsync(folder.Id, "Projects");
        await WaitUntilBlockedAsync();
        await unitOfWork.CommitAsync(Ct);

        (await renaming).StatusCode.Should().Be(HttpStatusCode.OK);
        (await LivePathsAsync()).Should().BeEquivalentTo("Archive/", "Archive/Projects/");
    }

    [Fact]
    public async Task RenameFolder_whileItIsBeingDeleted_staysInTheTrash()
    {
        var folder = await FolderAsync("Work");
        await FileAsync("plan.md", folder.Id);

        using var scope = Factory.Services.CreateScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        await unitOfWork.BeginTransactionAsync(Ct);
        await unitOfWork.Locks.LockTreeAsync(UserId, Ct);
        await unitOfWork.Directories.DeleteDirectoryTreeAsync(folder.Id, UserId, Ct);

        var renaming = RenameFolderAsync(folder.Id, "Projects");
        await WaitUntilBlockedAsync();
        await unitOfWork.CommitAsync(Ct);

        (await renaming).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await LivePathsAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task MoveFolders_ontoTakenNames_numbersThemAndSaysSo()
    {
        var archive = await FolderAsync("Archive");
        await FolderAsync("Music", archive.Id);
        await FolderAsync("Photos", archive.Id, DateTime.UtcNow);
        var music = await FolderAsync("Music");
        await FileAsync("song.flac", music.Id);
        var photos = await FolderAsync("Photos");
        var other = await FolderAsync("Other");
        var otherMusic = await FolderAsync("Music", other.Id);

        var renamed = await RenamedAsync(await PostFoldersAsync(archive.Id, music.Id, photos.Id, otherMusic.Id));

        renamed.Should().BeEquivalentTo([
            new RenamedItemDto { Id = music.Id, OldName = "Music", Name = "Music (2)" },
            new RenamedItemDto { Id = otherMusic.Id, OldName = "Music", Name = "Music (3)" },
        ]);
        (await LivePathsAsync()).Should().BeEquivalentTo("Archive/", "Archive/Music/", "Archive/Music (2)/",
            "Archive/Music (2)/song.flac", "Archive/Photos/", "Archive/Music (3)/", "Other/");
    }

    [Fact]
    public async Task MoveFiles_ontoTakenNames_numbersThemAndSaysSo()
    {
        var notes = await FolderAsync("Notes");
        await FileAsync("Ideas.md", notes.Id);
        await FileAsync("todo.md", notes.Id, DateTime.UtcNow);
        var ideas = await FileAsync("ideas.md");
        var todo = await FileAsync("todo.md");

        var renamed = await RenamedAsync(await PostFilesAsync(notes.Id, ideas.Id, todo.Id));

        renamed.Should().BeEquivalentTo([
            new RenamedItemDto { Id = ideas.Id, OldName = "ideas.md", Name = "ideas (2).md" },
        ]);
        (await LivePathsAsync()).Should()
            .BeEquivalentTo("Notes/", "Notes/Ideas.md", "Notes/ideas (2).md", "Notes/todo.md");
    }

    [Fact]
    public async Task Move_backWithTheOldNames_undoesTheNumbering()
    {
        var archive = await FolderAsync("Archive");
        await FolderAsync("Music", archive.Id);
        await FileAsync("plan.md", archive.Id);
        var music = await FolderAsync("Music");
        var plan = await FileAsync("plan.md");
        await RenamedAsync(await PostFoldersAsync(archive.Id, music.Id));
        await RenamedAsync(await PostFilesAsync(archive.Id, plan.Id));

        var folders = await Auth.PostAsJsonAsync("/api/directories/move", new
        {
            directoryIds = new[] { music.Id },
            destinationId = (Guid?)null,
            names = new Dictionary<Guid, string> { [music.Id] = "Music", [plan.Id] = "what now?.md" },
        }, Ct);
        var files = await Auth.PostAsJsonAsync("/api/files/move", new
        {
            fileIds = new[] { plan.Id },
            destinationId = (Guid?)null,
            names = new Dictionary<Guid, string> { [plan.Id] = "plan.md" },
        }, Ct);

        (await RenamedAsync(folders)).Should().BeEmpty();
        (await RenamedAsync(files)).Should().BeEmpty();
        (await LivePathsAsync()).Should()
            .BeEquivalentTo("Archive/", "Archive/Music/", "Archive/plan.md", "Music/", "plan.md");
    }

    [Theory]
    [InlineData("")]
    [InlineData("a/b")]
    public async Task MoveFolders_withANameFoldersCannotHave_isRefused(string name)
    {
        var archive = await FolderAsync("Archive");
        var music = await FolderAsync("Music");

        var response = await Auth.PostAsJsonAsync("/api/directories/move", new
        {
            directoryIds = new[] { music.Id },
            destinationId = archive.Id,
            names = new Dictionary<Guid, string> { [music.Id] = name },
        }, Ct);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await LivePathsAsync()).Should().BeEquivalentTo("Archive/", "Music/");
    }

    [Fact]
    public async Task MoveFiles_withoutAName_isRefused()
    {
        var plan = await FileAsync("plan.md");
        var archive = await FolderAsync("Archive");

        var response = await Auth.PostAsJsonAsync("/api/files/move", new
        {
            fileIds = new[] { plan.Id },
            destinationId = archive.Id,
            names = new Dictionary<Guid, string> { [plan.Id] = "" },
        }, Ct);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Move_toWhereItAlreadyIs_changesNothing()
    {
        var folder = await FolderAsync("Work");
        var subfolder = await FolderAsync("2025", folder.Id);
        var file = await FileAsync("plan.md", folder.Id);

        (await RenamedAsync(await PostFoldersAsync(folder.Id, subfolder.Id))).Should().BeEmpty();
        (await RenamedAsync(await PostFilesAsync(folder.Id, file.Id))).Should().BeEmpty();

        (await LivePathsAsync()).Should().BeEquivalentTo("Work/", "Work/2025/", "Work/plan.md");
    }

    [Fact]
    public async Task MoveFolders_folderWithItsOwnSubfolders_keepsTheStructure()
    {
        var archive = await FolderAsync("Archive");
        var album = await FolderAsync("Album");
        var disc = await FolderAsync("Disc 1", album.Id);
        var scans = await FolderAsync("Scans", disc.Id);

        await RenamedAsync(await PostFoldersAsync(archive.Id, scans.Id, album.Id, disc.Id));

        (await LivePathsAsync()).Should().BeEquivalentTo("Archive/", "Archive/Album/", "Archive/Album/Disc 1/",
            "Archive/Album/Disc 1/Scans/");
    }

    [Fact]
    public async Task MoveFolders_intoASubfolderOfOne_movesNone()
    {
        var album = await FolderAsync("Album");
        var disc = await FolderAsync("Disc 1", album.Id);
        var other = await FolderAsync("Other");

        var response = await PostFoldersAsync(disc.Id, other.Id, album.Id);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await LivePathsAsync()).Should().BeEquivalentTo("Album/", "Album/Disc 1/", "Other/");
    }

    [Fact]
    public async Task MoveFolders_oneIsAlreadyDeleted_movesNone()
    {
        var archive = await FolderAsync("Archive");
        var work = await FolderAsync("Work");
        var gone = await FolderAsync("Gone", deletedAt: DateTime.UtcNow);

        var response = await PostFoldersAsync(archive.Id, work.Id, gone.Id);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await LivePathsAsync()).Should().BeEquivalentTo("Archive/", "Work/");
    }

    [Fact]
    public async Task MoveFolders_intoEachOtherAtOnce_oneIsRefused()
    {
        for (var attempt = 1; attempt <= 15; attempt++)
        {
            var a = await FolderAsync($"a{attempt}");
            var b = await FolderAsync($"b{attempt}");

            var responses = await Task.WhenAll(PostFoldersAsync(b.Id, a.Id), PostFoldersAsync(a.Id, b.Id));

            responses.Select(r => r.StatusCode).Should()
                .BeEquivalentTo([HttpStatusCode.OK, HttpStatusCode.Conflict]);
        }
    }

    [Fact]
    public async Task MoveFiles_sameNameFromTwoFoldersAtOnce_endsWithTwoNames()
    {
        var target = await FolderAsync("Target");
        var first = await FolderAsync("First");
        var second = await FolderAsync("Second");
        var a = await FileAsync("plan.md", first.Id);
        var b = await FileAsync("plan.md", second.Id);

        await Task.WhenAll(PostFilesAsync(target.Id, a.Id), PostFilesAsync(target.Id, b.Id));

        (await LivePathsAsync()).Should().BeEquivalentTo("Target/", "First/", "Second/", "Target/plan.md",
            "Target/plan (2).md");
    }

    [Fact]
    public async Task Move_ontoATakenName_showsBothChangesInTheHistory()
    {
        var archive = await FolderAsync("Archive");
        await FileAsync("plan.md", archive.Id);
        var plan = await FileAsync("plan.md");

        await RenamedAsync(await PostFilesAsync(archive.Id, plan.Id));

        var events = await DbAsync(db => db.AuditLogs.Where(a => a.EntityId == plan.Id).Select(a => a.EventCode)
            .ToListAsync(Ct));
        events.Should().Contain([AuditEventCode.FileMoved, AuditEventCode.FileRenamed]);
    }

    [Fact]
    public async Task RenameFile_toATakenName_isRefused()
    {
        var folder = await FolderAsync("Work");
        await FileAsync("Plan.md", folder.Id);
        await FileAsync("old.md", folder.Id, DateTime.UtcNow);
        await FileAsync("elsewhere.md");
        var draft = await FileAsync("draft.md", folder.Id);

        Task<HttpResponseMessage> RenameAsync(string name) =>
            Auth.PatchAsJsonAsync($"/api/files/{draft.Id}/metadata", new { name }, Ct);

        var taken = await RenameAsync("plan.md");

        taken.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await taken.Content.ReadAsStringAsync(Ct)).Should().Contain("already exists in this folder");
        (await LivePathsAsync()).Should().Contain("Work/draft.md");

        foreach (var free in new[] { "old.md", "elsewhere.md", "Elsewhere.md" })
            (await RenameAsync(free)).StatusCode.Should().Be(HttpStatusCode.OK);

        (await LivePathsAsync()).Should().Contain("Work/Elsewhere.md");
    }
}
