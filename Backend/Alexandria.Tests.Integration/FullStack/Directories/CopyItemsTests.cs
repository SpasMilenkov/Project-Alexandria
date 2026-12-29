using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Alexandria.Common;
using Alexandria.Data.Context;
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
/// A copy never lands in a deleted folder, never takes a name a live item has, and says which
/// copies were numbered.
/// </summary>
public class CopyItemsTests(AlexandriaFixture fixture) : FullStackTestBase(fixture)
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

    private Task<HttpResponseMessage> CopyFolderAsync(Guid? destinationId, Guid id) =>
        Auth.PostAsJsonAsync("/api/directories/copy", new { directoryId = id, destinationId }, Ct);

    private Task<HttpResponseMessage> CopyFilesAsync(Guid? destinationId, params Guid[] ids) =>
        Auth.PostAsJsonAsync("/api/files/copy", new { fileIds = ids, destinationId }, Ct);

    private static async Task<List<RenamedItemDto>> RenamedAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync(Ct);
        response.StatusCode.Should().Be(HttpStatusCode.OK, body);

        return JsonDocument.Parse(body).RootElement.GetProperty("renamed")
            .Deserialize<List<RenamedItemDto>>(JsonSerializerOptions.Web)!;
    }

    private Task<List<string>> LiveFileNamesAsync(Guid folderId) =>
        DbAsync(db => db.Files.Where(f => f.DirectoryId == folderId && f.DeletedAt == null)
            .Select(f => f.Name).ToListAsync(Ct));

    private async Task WaitUntilBlockedAsync()
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            var blocked = await DbAsync(db => db.Database
                .SqlQuery<int>($"""SELECT COUNT(*)::int AS "Value" FROM pg_locks WHERE NOT granted""").SingleAsync(Ct));
            if (blocked >= 1) return;

            await Task.Delay(50, Ct);
        }

        Assert.Fail("Expected the copy to be waiting for a lock.");
    }

    [Fact]
    public async Task CopyFiles_saysWhichCopyWasNumbered()
    {
        var destination = await FolderAsync("Destination");
        var taken = await FileAsync("song.mp3");
        var free = await FileAsync("notes.md");
        await FileAsync("Song.mp3", destination.Id);
        await FileAsync("notes.md", destination.Id, deletedAt: DateTime.UtcNow);

        var renamed = await RenamedAsync(await CopyFilesAsync(destination.Id, taken.Id, free.Id));

        var copy = await DbAsync(db => db.Files.SingleAsync(f => f.Name == "song (2).mp3", Ct));
        renamed.Should().BeEquivalentTo([
            new RenamedItemDto { Id = copy.Id, OldName = "song.mp3", Name = "song (2).mp3" },
        ]);
        (await LiveFileNamesAsync(destination.Id)).Should().BeEquivalentTo("Song.mp3", "song (2).mp3", "notes.md");
    }

    [Fact]
    public async Task CopyFolder_nextToItself_saysItWasNumbered()
    {
        var folder = await FolderAsync("Photos");
        await FileAsync("a.jpg", folder.Id);

        var renamed = await RenamedAsync(await CopyFolderAsync(null, folder.Id));

        var copy = await DbAsync(db => db.Directories.SingleAsync(d => d.Name == "Photos (2)", Ct));
        renamed.Should().BeEquivalentTo([
            new RenamedItemDto { Id = copy.Id, OldName = "Photos", Name = "Photos (2)" },
        ]);
        (await LiveFileNamesAsync(copy.Id)).Should().BeEquivalentTo("a.jpg");
    }

    [Fact]
    public async Task CopyFolder_whoseNameIsFree_renamesNothing()
    {
        var destination = await FolderAsync("Destination");
        var folder = await FolderAsync("Photos");

        (await RenamedAsync(await CopyFolderAsync(destination.Id, folder.Id))).Should().BeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Copy_whileTheDestinationIsBeingDeleted_waitsAndIsRefused(bool copiesFolder)
    {
        var destination = await FolderAsync("Old");
        var folder = await FolderAsync("Work");
        var file = await FileAsync("plan.md");

        using var scope = Factory.Services.CreateScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        await unitOfWork.BeginTransactionAsync(Ct);
        await unitOfWork.Locks.LockTreeAsync(UserId, Ct);
        await unitOfWork.Directories.DeleteDirectoryTreeAsync(destination.Id, UserId, Ct);

        var copying = copiesFolder
            ? CopyFolderAsync(destination.Id, folder.Id)
            : CopyFilesAsync(destination.Id, file.Id);
        await WaitUntilBlockedAsync();
        await unitOfWork.CommitAsync(Ct);

        (await copying).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await DbAsync(db => db.Files.CountAsync(Ct))).Should().Be(1);
        (await DbAsync(db => db.Directories.CountAsync(d => d.DeletedAt == null, Ct))).Should().Be(1);
    }

    [Fact]
    public async Task CopyFiles_twiceAtOnce_neverPicksOneNameTwice()
    {
        var destination = await FolderAsync("Destination");
        var file = await FileAsync("song.mp3");

        var responses = await Task.WhenAll(
            Enumerable.Range(0, 5).Select(_ => CopyFilesAsync(destination.Id, file.Id)));

        responses.Should().OnlyContain(r => r.StatusCode == HttpStatusCode.OK);
        (await LiveFileNamesAsync(destination.Id)).Should().BeEquivalentTo(
            "song.mp3", "song (2).mp3", "song (3).mp3", "song (4).mp3", "song (5).mp3");
    }
}
