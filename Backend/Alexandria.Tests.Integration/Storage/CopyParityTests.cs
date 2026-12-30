using Alexandria.Data;
using Alexandria.Data.Models;
using Alexandria.Data.Models.Enumerators;
using Alexandria.Dto.Directories;
using Alexandria.Dto.Files;
using Alexandria.Repositories;
using Alexandria.Tests.Common.Builders;
using Alexandria.Tests.Common.Fixtures;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Xunit;
using Directory = Alexandria.Data.Models.Directory;
using File = Alexandria.Data.Models.File;

namespace Alexandria.Tests.Integration.Storage;

/// <summary>
/// File copy and folder copy share one clone step, so both follow the same rules for names,
/// tags, trash and folder sizes.
/// </summary>
[Collection("Database")]
public class CopyParityTests(DatabaseFixture fixture) : IAsyncLifetime
{
    private const long FileSize = 4096;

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

    [Theory]
    [InlineData(false, "song (2).mp3")]
    [InlineData(true, "song.mp3")]
    public async Task CopyFiles_nameInUse_onlyALiveFileNumbersTheCopy(bool trashed, string expected)
    {
        var source = await SeedDirectoryAsync("Source", parentId: null);
        var destination = await SeedDirectoryAsync("Destination", parentId: null);
        var file = await SeedFileAsync(source.Id, "song.mp3");
        await SeedFileAsync(destination.Id, "song.mp3", deletedAt: trashed ? DateTime.UtcNow : null);

        CopiedFiles copies;
        await using (var db = fixture.CreateDbContext())
            copies = await new FileRepository(db, new TransactionLocks(db))
                .CopyFilesAsync([file.Id], destination.Id, _userId, Ct);

        var copy = await GetFileAsync(copies.Ids.Single());
        copy.Name.Should().Be(expected);
        copy.DirectoryId.Should().Be(destination.Id);
    }

    [Fact]
    public async Task CopyFiles_keepsEveryTagIncludingTombstones()
    {
        var source = await SeedDirectoryAsync("Source", parentId: null);
        var file = await SeedFileAsync(source.Id, "song.mp3");
        var userTag = await SeedTagAsync(file.Id, TagSource.User);
        var autoTag = await SeedTagAsync(file.Id, TagSource.Auto);
        var tombstone = await SeedTagAsync(file.Id, TagSource.Suppressed);

        CopiedFiles copies;
        await using (var db = fixture.CreateDbContext())
            copies = await new FileRepository(db, new TransactionLocks(db))
                .CopyFilesAsync([file.Id], source.Id, _userId, Ct);

        await using var read = fixture.CreateDbContext();
        var copiedTags = await read.FileTags
            .Where(ft => ft.FileId == copies.Ids.Single())
            .Select(ft => new { ft.TagId, ft.Source })
            .ToListAsync(Ct);

        copiedTags.Should().BeEquivalentTo([
            new { TagId = userTag, Source = TagSource.User },
            new { TagId = autoTag, Source = TagSource.Auto },
            new { TagId = tombstone, Source = TagSource.Suppressed },
        ]);
    }

    [Theory]
    [InlineData(false, "Photos (2)")]
    [InlineData(true, "Photos")]
    public async Task CopyDirectory_nameInUse_onlyALiveFolderNumbersTheCopy(bool trashed, string expected)
    {
        var destination = await SeedDirectoryAsync("Destination", parentId: null);
        var source = await SeedDirectoryAsync("Photos", parentId: null);
        await SeedDirectoryAsync("Photos", parentId: destination.Id, deletedAt: trashed ? DateTime.UtcNow : null);

        CopiedDirectory copied;
        await using (var db = fixture.CreateDbContext())
            copied = await new DirectoryRepository(db, new TransactionLocks(db))
                .CopyDirectoryAsync(source.Id, destination.Id, _userId, Ct);

        await using var read = fixture.CreateDbContext();
        var copy = await read.Directories.SingleAsync(d => d.Id == copied.DirectoryId, Ct);

        copy.Name.Should().Be(expected);
    }

    [Fact]
    public async Task CopyDirectory_freeName_isKeptAndTheCopyCountsInTheFolderSize()
    {
        var destination = await SeedDirectoryAsync("Destination", parentId: null);
        var source = await SeedDirectoryAsync("Photos", parentId: null);
        await SeedFileAsync(source.Id, "a.jpg");

        CopiedDirectory result;
        await using (var db = fixture.CreateDbContext())
            result = await new DirectoryRepository(db, new TransactionLocks(db))
                .CopyDirectoryAsync(source.Id, destination.Id, _userId, Ct);

        await using var read = fixture.CreateDbContext();
        var copied = await read.Directories.SingleAsync(d => d.ParentId == destination.Id, Ct);

        copied.Id.Should().Be(result.DirectoryId);
        copied.Name.Should().Be("Photos");
        copied.DirectFilesSize.Should().Be(FileSize);
        result.FileIds.Should().ContainSingle();
    }

    [Fact]
    public async Task CopyDirectory_leavesTrashedSubfoldersAndFilesBehind()
    {
        var destination = await SeedDirectoryAsync("Destination", parentId: null);
        var source = await SeedDirectoryAsync("Source", parentId: null);
        var trashed = await SeedDirectoryAsync("Old", parentId: source.Id, deletedAt: DateTime.UtcNow);
        await SeedFileAsync(trashed.Id, "inside-trashed-folder.txt");
        await SeedFileAsync(source.Id, "trashed.txt", deletedAt: DateTime.UtcNow);
        var kept = await SeedFileAsync(source.Id, "kept.txt");

        CopiedDirectory result;
        await using (var db = fixture.CreateDbContext())
            result = await new DirectoryRepository(db, new TransactionLocks(db))
                .CopyDirectoryAsync(source.Id, destination.Id, _userId, Ct);

        (await GetFileAsync(result.FileIds.Single())).Name.Should().Be(kept.Name);

        await using var read = fixture.CreateDbContext();
        var copiedRoot = await read.Directories.SingleAsync(d => d.ParentId == destination.Id, Ct);
        (await read.Directories.AnyAsync(d => d.ParentId == copiedRoot.Id, Ct)).Should().BeFalse();
    }

    private async Task<File> GetFileAsync(Guid fileId)
    {
        await using var db = fixture.CreateDbContext();

        return await db.Files.SingleAsync(f => f.Id == fileId, Ct);
    }

    private async Task<Directory> SeedDirectoryAsync(string name, Guid? parentId, DateTime? deletedAt = null)
    {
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

    private async Task<File> SeedFileAsync(Guid directoryId, string name, DateTime? deletedAt = null)
    {
        await using var db = fixture.CreateDbContext();

        var content = new ContentObjectBuilder().Build();
        var version = new FileVersionBuilder()
            .WithContentObject(content)
            .WithCreatedBy(_userId)
            .WithSize(FileSize)
            .Build();
        var file = new FileBuilder()
            .WithOwner(_userId)
            .WithDirectory(directoryId)
            .WithName(name)
            .WithDeletedAt(deletedAt)
            .Build();

        version.File = file;
        db.AddRange(content, version, file);
        await db.SaveChangesAsync(Ct);

        // Set after the insert because File and FileVersion reference each other
        file.CurrentVersionId = version.Id;
        await db.SaveChangesAsync(Ct);

        return file;
    }

    private async Task<Guid> SeedTagAsync(Guid fileId, TagSource source)
    {
        await using var db = fixture.CreateDbContext();
        var tag = new TagBuilder().WithOwner(_userId).WithName($"tag-{Guid.NewGuid():N}").Build();

        db.Tags.Add(tag);
        db.FileTags.Add(new FileTag
        {
            Id = Guid.NewGuid(),
            FileId = fileId,
            TagId = tag.Id,
            Source = source,
            CreatedAt = DateTime.UtcNow,
        });
        await db.SaveChangesAsync(Ct);

        return tag.Id;
    }
}