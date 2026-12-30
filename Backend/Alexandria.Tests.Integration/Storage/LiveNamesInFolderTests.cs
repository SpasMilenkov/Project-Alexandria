using Alexandria.Data;
using Alexandria.Repositories;
using Alexandria.Tests.Common.Builders;
using Alexandria.Tests.Common.Fixtures;
using AwesomeAssertions;
using Xunit;
using File = Alexandria.Data.Models.File;

namespace Alexandria.Tests.Integration.Storage;

/// <summary>
/// Note names are picked from this query, and a mock can't show which rows its filter keeps, so
/// it runs on a real database.
/// </summary>
[Collection("Database")]
public class LiveNamesInFolderTests(DatabaseFixture fixture) : IAsyncLifetime
{
    private readonly Guid _userId = Guid.NewGuid();
    private readonly Guid _otherUserId = Guid.NewGuid();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await using var db = fixture.CreateDbContext();
        db.Users.Add(new UserBuilder().WithId(_userId).Build());
        db.Users.Add(new UserBuilder().WithId(_otherUserId).Build());
        await db.SaveChangesAsync(Ct);
    }

    public async ValueTask DisposeAsync()
    {
        await fixture.ResetAsync();
    }

    [Fact]
    public async Task GetLiveNamesInFolder_listsOnlyTheOwnersLiveFilesInThatFolder()
    {
        var folder = await SeedFolderAsync("Notes");
        var elsewhere = await SeedFolderAsync("Elsewhere");

        await SeedFileAsync("Ideas.md", folder);
        await SeedFileAsync("Trashed.md", folder, deleted: true);
        await SeedFileAsync("Other folder.md", elsewhere);
        await SeedFileAsync("At root.md", null);
        await SeedFileAsync("Not mine.md", folder, ownerId: _otherUserId);

        var names = await GetNamesAsync(folder, exceptFileId: null);

        names.Should().BeEquivalentTo("Ideas.md");
        names.Contains("IDEAS.MD").Should().BeTrue();
    }

    [Fact]
    public async Task GetLiveNamesInFolder_leavesOutTheFileBeingRenamed()
    {
        var folder = await SeedFolderAsync("Notes");
        var renamed = await SeedFileAsync("Draft.md", folder);
        await SeedFileAsync("Ideas.md", folder);

        var names = await GetNamesAsync(folder, renamed.Id);

        names.Should().BeEquivalentTo("Ideas.md");
    }

    [Fact]
    public async Task GetLiveNamesInFolder_rootFolder_readsFilesWithNoFolder()
    {
        var folder = await SeedFolderAsync("Notes");
        await SeedFileAsync("At root.md", null);
        await SeedFileAsync("Ideas.md", folder);

        var names = await GetNamesAsync(null, exceptFileId: null);

        names.Should().BeEquivalentTo("At root.md");
    }

    private async Task<HashSet<string>> GetNamesAsync(Guid? directoryId, Guid? exceptFileId)
    {
        await using var db = fixture.CreateDbContext();

        return await new FileRepository(db, new TransactionLocks(db))
            .GetLiveNamesInFolderAsync(directoryId, _userId, exceptFileId, Ct);
    }

    private async Task<Guid> SeedFolderAsync(string name)
    {
        await using var db = fixture.CreateDbContext();
        var directory = new DirectoryBuilder().WithOwner(_userId).WithName(name).Build();

        db.Directories.Add(directory);
        await db.SaveChangesAsync(Ct);

        return directory.Id;
    }

    private async Task<File> SeedFileAsync(string name, Guid? directoryId, bool deleted = false,
        Guid? ownerId = null)
    {
        DateTime? deletedAt = null;
        if (deleted) deletedAt = DateTime.UtcNow;

        await using var db = fixture.CreateDbContext();
        var file = new FileBuilder()
            .WithName(name)
            .WithMimeType("text/markdown")
            .WithOwner(ownerId ?? _userId)
            .WithDirectory(directoryId)
            .WithDeletedAt(deletedAt)
            .Build();

        db.Files.Add(file);
        await db.SaveChangesAsync(Ct);

        return file;
    }
}
