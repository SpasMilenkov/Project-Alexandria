using System.Net;
using System.Net.Http.Json;
using Alexandria.Data.Context;
using Alexandria.Dto.Files;
using Alexandria.Dto.Trash;
using Alexandria.Tests.Common.Fixtures;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using Directory = Alexandria.Data.Models.Directory;
using File = Alexandria.Data.Models.File;

namespace Alexandria.Tests.Integration.FullStack.Directories;

public class TrashTests(AlexandriaFixture fixture) : FullStackTestBase(fixture)
{
    private const string Route = "/api/trash";

    // Whole seconds, because Postgres rounds to microseconds and .NET doesn't.
    private static readonly DateTime Now =
        new(DateTime.UtcNow.Ticks / TimeSpan.TicksPerSecond * TimeSpan.TicksPerSecond, DateTimeKind.Utc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private Task<Directory> TrashedFolderAsync(string name, DateTime deletedAt, Guid? parentId = null) =>
        SeedDirectoryAsync(parentId, b => b.WithName(name).WithDeletedAt(deletedAt));

    private Task<File> TrashedFileAsync(string name, DateTime deletedAt, Guid? directoryId = null, long size = 10) =>
        SeedFileWithVersionAsync(
            f => f.WithName(name).WithDirectory(directoryId).WithDeletedAt(deletedAt),
            v => v.WithSize(size));

    private async Task<PaginatedResult<TrashItemDto>> GetAsync(string route)
    {
        var page = await Auth.GetFromJsonAsync<PaginatedResult<TrashItemDto>>(route, Ct);

        return page!;
    }

    [Fact]
    public async Task GetTrash_folderDeletedWithContents_isOneRowWithTotals()
    {
        var home = await SeedDirectoryAsync(configure: b => b.WithName("Music"));
        var album = await TrashedFolderAsync("Album", Now, home.Id);
        var disc = await TrashedFolderAsync("Disc 1", Now, album.Id);
        await TrashedFileAsync("cover.jpg", Now, album.Id, size: 30);
        await TrashedFileAsync("01.flac", Now, disc.Id, size: 70);

        var page = await GetAsync(Route);

        page.TotalCount.Should().Be(1);
        var row = page.Items.Should().ContainSingle().Subject;
        row.Id.Should().Be(album.Id);
        row.IsDirectory.Should().BeTrue();
        row.FileCount.Should().Be(2);
        row.DirectoryCount.Should().Be(1);
        row.Size.Should().Be(100);
        row.RestorableUntil.Should().Be(Now.AddDays(30));
        row.Location.Select(p => (p.Name, p.IsInTrash)).Should().Equal(("Music", false));
    }

    [Fact]
    public async Task GetTrash_fileDeletedBeforeItsFolder_isItsOwnRowAndMarksTheFolder()
    {
        var bills = await TrashedFolderAsync("Bills", Now);
        var invoice = await TrashedFileAsync("invoice.pdf", Now.AddDays(-2), bills.Id);

        var page = await GetAsync(Route);

        page.Items.Select(i => i.Name).Should().Equal("Bills", "invoice.pdf");
        page.Items.First().FileCount.Should().Be(0);
        var row = page.Items.Single(i => i.Id == invoice.Id);
        row.Location.Select(p => (p.Name, p.IsInTrash)).Should().Equal(("Bills", true));
    }

    [Fact]
    public async Task GetTrash_search_findsItemsInsideDeletedFolders()
    {
        var album = await TrashedFolderAsync("Album", Now);
        var disc = await TrashedFolderAsync("Disc 1", Now, album.Id);
        var cover = await TrashedFileAsync("cover.jpg", Now, disc.Id);

        var page = await GetAsync($"{Route}?nameContains=cover");

        var row = page.Items.Should().ContainSingle().Subject;
        row.Id.Should().Be(cover.Id);
        row.Location.Select(p => p.Name).Should().Equal("Album", "Disc 1");
    }

    [Fact]
    public async Task GetTrash_search_putsTheBestMatchBeforeNewerOnes()
    {
        await TrashedFileAsync("invoice 2026 02.pdf", Now);
        await TrashedFileAsync("invoice 2026 01.pdf", Now.AddDays(-10));
        await TrashedFileAsync("invoice 2026 01.pdf", Now.AddDays(-5));

        var page = await GetAsync($"{Route}?nameContains=invoice%202026%2001");

        page.Items.Select(i => (i.Name, i.DeletedAt)).Should().Equal(
            ("invoice 2026 01.pdf", Now.AddDays(-5)),
            ("invoice 2026 01.pdf", Now.AddDays(-10)),
            ("invoice 2026 02.pdf", Now));
    }

    [Fact]
    public async Task GetTrash_notRestorableItems_areLeftOut()
    {
        await TrashedFolderAsync("Expired folder", Now.AddDays(-31));
        await TrashedFileAsync("expired.txt", Now.AddDays(-31));
        await SeedFileWithVersionAsync(f => f.WithName("live.txt"));
        var purged = await TrashedFileAsync("purged.txt", Now);

        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AlexandriaDbContext>();
            await db.Files.Where(f => f.Id == purged.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(f => f.CurrentVersionId, (Guid?)null), Ct);
        }

        var page = await GetAsync(Route);

        page.Items.Should().BeEmpty();
        page.TotalCount.Should().Be(0);
    }

    [Fact]
    public async Task GetTrash_mixedItems_pagesNewestFirst()
    {
        await TrashedFileAsync("oldest.txt", Now.AddDays(-3));
        await TrashedFolderAsync("Middle", Now.AddDays(-2));
        await TrashedFileAsync("newest.txt", Now.AddDays(-1));

        var first = await GetAsync($"{Route}?page=1&pageSize=2");
        var second = await GetAsync($"{Route}?page=2&pageSize=2");

        first.Items.Select(i => i.Name).Should().Equal("newest.txt", "Middle");
        first.TotalCount.Should().Be(3);
        second.Items.Select(i => i.Name).Should().Equal("oldest.txt");
    }

    [Fact]
    public async Task GetTrash_otherUsersItems_areLeftOut()
    {
        await TrashedFileAsync("mine.txt", Now);

        var stranger = Factory.CreateAuthenticatedClient(Guid.NewGuid());
        var page = await stranger.GetFromJsonAsync<PaginatedResult<TrashItemDto>>(Route, Ct);

        page!.Items.Should().BeEmpty();
    }

    [Fact]
    public async Task GetTrashContents_listsOnlyWhatWasDeletedWithTheFolder()
    {
        var album = await TrashedFolderAsync("Album", Now);
        await TrashedFileAsync("b.flac", Now, album.Id);
        await TrashedFileAsync("a.flac", Now, album.Id);
        await TrashedFolderAsync("Scans", Now, album.Id);
        await TrashedFileAsync("deleted earlier.txt", Now.AddDays(-1), album.Id);

        var page = await GetAsync($"{Route}/directories/{album.Id}/contents");

        page.Items.Select(i => i.Name).Should().Equal("Scans", "a.flac", "b.flac");
    }

    [Fact]
    public async Task GetTrashContents_liveOrForeignFolder_isNotFound()
    {
        var live = await SeedDirectoryAsync();
        var trashed = await TrashedFolderAsync("Album", Now);
        var stranger = Factory.CreateAuthenticatedClient(Guid.NewGuid());

        var liveResponse = await Auth.GetAsync($"{Route}/directories/{live.Id}/contents", Ct);
        var foreignResponse = await stranger.GetAsync($"{Route}/directories/{trashed.Id}/contents", Ct);

        liveResponse.StatusCode.Should().Be(HttpStatusCode.NotFound);
        foreignResponse.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task GetTrash_deletedThroughTheApi_groupsTheFolder()
    {
        var album = await SeedDirectoryAsync(configure: b => b.WithName("Album"));
        var disc = await SeedDirectoryAsync(album.Id, b => b.WithName("Disc 1"));
        await SeedFileWithVersionAsync(f => f.WithName("01.flac").WithDirectory(disc.Id));

        var request = new HttpRequestMessage(HttpMethod.Delete, $"/api/directories/{album.Id}")
        {
            Content = JsonContent.Create(new { force = true })
        };
        (await Auth.SendAsync(request, Ct)).EnsureSuccessStatusCode();

        var row = (await GetAsync(Route)).Items.Should().ContainSingle().Subject;
        row.Name.Should().Be("Album");
        row.FileCount.Should().Be(1);
        row.DirectoryCount.Should().Be(1);
    }
}
