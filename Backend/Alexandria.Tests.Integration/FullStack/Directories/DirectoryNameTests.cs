using System.Net;
using System.Net.Http.Json;
using Alexandria.Data.Context;
using Alexandria.Tests.Common.Fixtures;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Alexandria.Tests.Integration.FullStack.Directories;

/// <summary>
/// Live folders in one place never share a name, Home included, and a trashed folder's name is free.
/// </summary>
public class DirectoryNameTests(AlexandriaFixture fixture) : FullStackTestBase(fixture)
{
    private const string Route = "/api/directories";
    private const string Name = "Music";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private async Task<int> LiveFoldersNamedAsync(string name, Guid? parentId = null)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AlexandriaDbContext>();

        return await db.Directories.CountAsync(
            d => d.Name == name && d.ParentId == parentId && d.OwnerId == UserId && d.DeletedAt == null, Ct);
    }

    private static async Task ShouldSayTheNameIsTakenAsync(HttpResponseMessage response)
    {
        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await response.Content.ReadAsStringAsync(Ct)).Should().Contain("already exists");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Create_nameOfATrashedFolder_isFree(bool inHome)
    {
        Guid? parentId = inHome ? null : (await SeedDirectoryAsync()).Id;
        await SeedDirectoryAsync(parentId, b => b.WithName(Name).WithDeletedAt(DateTime.UtcNow));

        var response = await Auth.PostAsJsonAsync(Route, new { name = Name, parentId }, Ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await LiveFoldersNamedAsync(Name, parentId)).Should().Be(1);
    }

    [Fact]
    public async Task Create_severalAtOnceInHome_makesOneFolder()
    {
        var responses = await Task.WhenAll(Enumerable.Range(0, 4)
            .Select(_ => Auth.PostAsJsonAsync(Route, new { name = Name, parentId = (Guid?)null }, Ct)));

        responses.Should().ContainSingle(r => r.StatusCode == HttpStatusCode.OK);
        responses.Where(r => r.StatusCode != HttpStatusCode.OK).Should()
            .OnlyContain(r => r.StatusCode == HttpStatusCode.Conflict);
        (await LiveFoldersNamedAsync(Name)).Should().Be(1);
    }

    [Fact]
    public async Task Create_nameUsedByAnotherUser_isFree()
    {
        var (_, otherUserId) = await CreateOtherUserAsync();
        await SeedDirectoryAsync(configure: b => b.WithName(Name).WithOwner(otherUserId));

        var response = await Auth.PostAsJsonAsync(Route, new { name = Name, parentId = (Guid?)null }, Ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Rename_toATrashedFoldersName_isAllowed()
    {
        var parent = await SeedDirectoryAsync();
        await SeedDirectoryAsync(parent.Id, b => b.WithName(Name).WithDeletedAt(DateTime.UtcNow));
        var folder = await SeedDirectoryAsync(parent.Id);

        var response = await Auth.PatchAsJsonAsync($"{Route}/{folder.Id}", new { name = Name }, Ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await LiveFoldersNamedAsync(Name, parent.Id)).Should().Be(1);
    }

    [Fact]
    public async Task Move_toHomeOntoATakenName_numbersTheMovedFolder()
    {
        var parent = await SeedDirectoryAsync();
        var folder = await SeedDirectoryAsync(parent.Id, b => b.WithName(Name));
        await SeedDirectoryAsync(configure: b => b.WithName(Name));

        var response = await Auth.PostAsJsonAsync($"{Route}/move",
            new { directoryIds = new[] { folder.Id }, destinationId = (Guid?)null }, Ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await LiveFoldersNamedAsync(Name)).Should().Be(1);
        (await LiveFoldersNamedAsync($"{Name} (2)")).Should().Be(1);
    }

    [Fact]
    public async Task Restore_ontoATakenName_numbersTheRestoredFolder()
    {
        var trashed = await SeedDirectoryAsync(configure: b => b.WithName(Name).WithDeletedAt(DateTime.UtcNow));
        await SeedDirectoryAsync(configure: b => b.WithName(Name));

        var response = await Auth.PostAsJsonAsync("/api/trash/restore",
            new { directoryIds = new[] { trashed.Id } }, Ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await LiveFoldersNamedAsync(Name)).Should().Be(1);
        (await LiveFoldersNamedAsync($"{Name} (2)")).Should().Be(1);
    }

    [Fact]
    public async Task Restore_folderHoldingAnOlderTrashedFolderOfTheSameName_leavesTheOlderOneInTheTrash()
    {
        var parent = await SeedDirectoryAsync();
        var older = await SeedDirectoryAsync(parent.Id,
            b => b.WithName(Name).WithDeletedAt(DateTime.UtcNow.AddDays(-1)));
        var newer = await SeedDirectoryAsync(parent.Id, b => b.WithName(Name));
        (await Auth.DeleteAsync($"{Route}/{parent.Id}?force=true", Ct)).EnsureSuccessStatusCode();

        var response = await Auth.PostAsJsonAsync("/api/trash/restore",
            new { directoryIds = new[] { parent.Id } }, Ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK);

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AlexandriaDbContext>();
        var live = await db.Directories.Where(d => d.DeletedAt == null).Select(d => d.Id).ToListAsync(Ct);
        live.Should().BeEquivalentTo([parent.Id, newer.Id]);
        live.Should().NotContain(older.Id);
    }

    [Fact]
    public async Task Copy_sameNamedFoldersAtOnce_numbersEachCopy()
    {
        var sources = new List<Guid>();
        for (var i = 0; i < 4; i++)
        {
            var album = await SeedDirectoryAsync();
            sources.Add((await SeedDirectoryAsync(album.Id, b => b.WithName(Name))).Id);
        }

        var responses = await Task.WhenAll(sources.Select(id =>
            Auth.PostAsJsonAsync($"{Route}/copy", new { directoryId = id, destinationId = (Guid?)null }, Ct)));

        responses.Should().OnlyContain(r => r.IsSuccessStatusCode);

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AlexandriaDbContext>();
        var names = await db.Directories
            .Where(d => d.ParentId == null && d.Name.StartsWith(Name))
            .Select(d => d.Name)
            .ToListAsync(Ct);
        names.Should().BeEquivalentTo([Name, $"{Name} (2)", $"{Name} (3)", $"{Name} (4)"]);
    }

    [Fact]
    public async Task UploadFolder_ontoATakenName_isRefused()
    {
        await SeedDirectoryAsync(configure: b => b.WithName(Name));

        var response = await Auth.PostAsJsonAsync($"{Route}/create-subtree",
            new { paths = new[] { $"{Name}/01.flac" } }, Ct);

        await ShouldSayTheNameIsTakenAsync(response);
        (await LiveFoldersNamedAsync(Name)).Should().Be(1);
    }
}
