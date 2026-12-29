using Alexandria.Data;
using Alexandria.Dto.Directories;
using Alexandria.Repositories;
using Alexandria.Tests.Common.Builders;
using Alexandria.Tests.Common.Fixtures;
using AwesomeAssertions;
using Xunit;
using Directory = Alexandria.Data.Models.Directory;

namespace Alexandria.Tests.Integration.Storage;

/// <summary>The subtree is one recursive SQL query, so its edges only show on a real database.</summary>
[Collection("Database")]
public class SubtreeIdsTests(DatabaseFixture fixture) : IAsyncLifetime
{
    private readonly Guid _userId = Guid.NewGuid();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await using var db = fixture.CreateDbContext();
        db.Users.Add(new UserBuilder().WithId(_userId).Build());
        await db.SaveChangesAsync(Ct);
    }

    public async ValueTask DisposeAsync()
    {
        await fixture.ResetAsync();
    }

    [Fact]
    public async Task GetSubtreeIds_includesTheRootsAndEveryLiveFolderBelowThem()
    {
        var album = await SeedAsync("Album", null);
        var disc = await SeedAsync("Disc 1", album.Id);
        var bonus = await SeedAsync("Bonus", disc.Id);
        var trashed = await SeedAsync("Trashed", album.Id, deleted: true);
        await SeedAsync("Under trashed", trashed.Id);
        var other = await SeedAsync("Other", null);
        var single = await SeedAsync("Single", null);

        var nodes = await GetSubtreeAsync([album.Id, single.Id]);

        nodes.Should().BeEquivalentTo(new[]
        {
            new DirectoryTreeNode { Id = album.Id, ParentId = null, Name = "Album" },
            new DirectoryTreeNode { Id = disc.Id, ParentId = album.Id, Name = "Disc 1" },
            new DirectoryTreeNode { Id = bonus.Id, ParentId = disc.Id, Name = "Bonus" },
            new DirectoryTreeNode { Id = single.Id, ParentId = null, Name = "Single" },
        });
        nodes.Select(n => n.Id).Should().NotContain(other.Id);
    }

    [Fact]
    public async Task GetSubtreeIds_overlappingRoots_listsEachFolderOnce()
    {
        var album = await SeedAsync("Album", null);
        var disc = await SeedAsync("Disc 1", album.Id);

        var nodes = await GetSubtreeAsync([album.Id, disc.Id]);

        nodes.Select(n => n.Id).Should().BeEquivalentTo([album.Id, disc.Id]);
    }

    [Fact]
    public async Task GetSubtreeIds_noRoots_isEmpty()
    {
        (await GetSubtreeAsync([])).Should().BeEmpty();
    }

    private async Task<IReadOnlyList<DirectoryTreeNode>> GetSubtreeAsync(Guid[] rootIds)
    {
        await using var db = fixture.CreateDbContext();

        return await new DirectoryRepository(db, new TransactionLocks(db)).GetSubtreeAsync(rootIds, Ct);
    }

    private async Task<Directory> SeedAsync(string name, Guid? parentId, bool deleted = false)
    {
        DateTime? deletedAt = null;
        if (deleted) deletedAt = DateTime.UtcNow;

        await using var db = fixture.CreateDbContext();
        var directory = new DirectoryBuilder()
            .WithOwner(_userId)
            .WithName(name)
            .WithParent(parentId)
            .WithDeletedAt(deletedAt)
            .Build();

        db.Directories.Add(directory);
        await db.SaveChangesAsync(Ct);

        return directory;
    }
}
