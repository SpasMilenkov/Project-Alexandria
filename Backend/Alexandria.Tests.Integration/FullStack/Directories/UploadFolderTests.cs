using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Alexandria.Common;
using Alexandria.Data.Context;
using Alexandria.Data.Models.Enumerators;
using Alexandria.Tests.Common.Fixtures;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Alexandria.Tests.Integration.FullStack.Directories;

/// <summary>
/// Uploading a folder again adds to the one that is already there, sends only what is new or
/// changed, and never leaves a live file inside a deleted folder.
/// </summary>
public class UploadFolderTests(AlexandriaFixture fixture) : FullStackTestBase(fixture)
{
    private const string ContentType = "text/plain";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed record StartedUpload(Guid? UploadId, string? UploadUrl, string? Error, UploadSkipReason? Skipped);

    private sealed record SavedUpload(bool Success, string? Error);

    private async Task<T> DbAsync<T>(Func<AlexandriaDbContext, Task<T>> query)
    {
        using var scope = Factory.Services.CreateScope();

        return await query(scope.ServiceProvider.GetRequiredService<AlexandriaDbContext>());
    }

    private async Task<Dictionary<string, Guid?>> CreateFoldersAsync(Guid? parentId, params string[] paths)
    {
        var response = await Auth.PostAsJsonAsync("/api/directories/create-subtree", new { parentId, paths }, Ct);
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));

        return (await response.Content.ReadFromJsonAsync<Dictionary<string, Guid?>>(Ct))!;
    }

    private object NewItem(string content, Guid? folderId, string? fileName)
    {
        var bytes = Encoding.UTF8.GetBytes(content);

        return new
        {
            contentType = ContentType,
            hash = Convert.ToHexString(Blake3Digest(bytes)).ToLowerInvariant(),
            contentLength = bytes.Length,
            directoryId = folderId,
            fileName,
        };
    }

    private async Task<StartedUpload> StartAsync(string content, Guid? folderId, string? fileName) =>
        (await PostBatchAsync<StartedUpload>("/api/files/init-upload/batch", NewItem(content, folderId, fileName)))
        .Single();

    private async Task<SavedUpload> SaveAsync(Guid uploadId, Guid? folderId, string fileName,
        NameTakenAction ifNameTaken = NameTakenAction.NewVersion) =>
        (await PostBatchAsync<SavedUpload>("/api/files/finalize-upload/batch",
            new { uploadId, directoryId = folderId, fileName, ifNameTaken })).Single();

    private async Task<List<T>> PostBatchAsync<T>(string route, params object[] items)
    {
        var response = await Auth.PostAsJsonAsync(route, new { items }, Ct);
        var body = await response.Content.ReadAsStringAsync(Ct);
        response.StatusCode.Should().Be(HttpStatusCode.OK, body);

        return JsonDocument.Parse(body).RootElement.GetProperty("results")
            .Deserialize<List<T>>(JsonSerializerOptions.Web)!;
    }

    private async Task<Guid> SendAsync(string content, Guid? folderId, string? fileName = null)
    {
        var started = await StartAsync(content, folderId, fileName);
        await PutToUploadUrlAsync(started.UploadUrl!, Encoding.UTF8.GetBytes(content), ContentType, Ct);

        return started.UploadId!.Value;
    }

    /// <summary>Uploads a folder as the apps do, and returns the paths that were skipped.</summary>
    private async Task<List<string>> UploadFolderAsync(Guid? parentId, params (string Path, string Content)[] files)
    {
        var folders = await CreateFoldersAsync(parentId, files.Select(f => f.Path).ToArray());
        var skipped = new List<string>();

        foreach (var (path, content) in files)
        {
            var name = path.Split('/')[^1];
            var started = await StartAsync(content, folders[path], name);

            if (started.Skipped is not null)
            {
                started.UploadId.Should().BeNull();
                skipped.Add(path);
                continue;
            }

            await PutToUploadUrlAsync(started.UploadUrl!, Encoding.UTF8.GetBytes(content), ContentType, Ct);
            var saved = await SaveAsync(started.UploadId!.Value, folders[path], name);
            saved.Success.Should().BeTrue(saved.Error);
        }

        return skipped;
    }

    /// <summary>Every live file as its path and how many versions it has.</summary>
    private async Task<List<string>> LiveFilesAsync()
    {
        var folders = await DbAsync(db => db.Directories.AsNoTracking().ToDictionaryAsync(d => d.Id, Ct));
        var files = await DbAsync(db => db.Files.AsNoTracking()
            .Where(f => f.DeletedAt == null)
            .Select(f => new { f.Name, f.DirectoryId, Versions = f.Versions.Count })
            .ToListAsync(Ct));

        string PathOf(Guid? folderId) => folderId is { } id
            ? $"{PathOf(folders[id].ParentId)}{folders[id].Name}/"
            : string.Empty;

        return files.Select(f => $"{PathOf(f.DirectoryId)}{f.Name} v{f.Versions}").ToList();
    }

    private Task<int> LiveFolderCountAsync() =>
        DbAsync(db => db.Directories.CountAsync(d => d.DeletedAt == null, Ct));

    private async Task WaitUntilBlockedAsync()
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            var blocked = await DbAsync(db => db.Database
                .SqlQuery<int>($"""SELECT COUNT(*)::int AS "Value" FROM pg_locks WHERE NOT granted""").SingleAsync(Ct));
            if (blocked > 0) return;

            await Task.Delay(50, Ct);
        }

        Assert.Fail("Expected a request to be waiting for a lock.");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UploadFolder_again_sendsOnlyWhatIsNewOrChanged(bool inHome)
    {
        Guid? parentId = inHome ? null : (await SeedDirectoryAsync(configure: b => b.WithName("Work"))).Id;
        var prefix = inHome ? string.Empty : "Work/";

        await UploadFolderAsync(parentId, ("Trip/plan.md", "plan"), ("Trip/Days/one.md", "one"));
        var folders = await LiveFolderCountAsync();

        var skipped = await UploadFolderAsync(parentId,("Trip/plan.md", "a new plan"),
            ("Trip/Days/one.md", "one"), ("Trip/Days/two.md", "two"), ("Trip/Photos/1.txt", "one"));

        skipped.Should().Equal("Trip/Days/one.md");
        (await LiveFilesAsync()).Should().BeEquivalentTo($"{prefix}Trip/plan.md v2", $"{prefix}Trip/Days/one.md v1",
            $"{prefix}Trip/Days/two.md v1", $"{prefix}Trip/Photos/1.txt v1");
        (await LiveFolderCountAsync()).Should().Be(folders + 1, "only Photos is new");
    }

    [Fact]
    public async Task UploadFolder_whoseNameIsInTheTrash_makesANewFolder()
    {
        var trashed = await SeedDirectoryAsync(configure: b => b.WithName("Trip").WithDeletedAt(DateTime.UtcNow));

        var folders = await CreateFoldersAsync(null, "Trip/plan.md");

        folders["Trip/plan.md"].Should().NotBeNull().And.NotBe(trashed.Id);
        (await DbAsync(db => db.Directories.SingleAsync(d => d.Id == trashed.Id, Ct))).DeletedAt.Should().NotBeNull();
    }

    [Fact]
    public async Task UploadFolder_whoseNameAnotherUserHas_makesANewFolder()
    {
        var (_, otherUserId) = await CreateOtherUserAsync();
        var theirs = await SeedDirectoryAsync(configure: b => b.WithName("Trip").WithOwner(otherUserId));

        var folders = await CreateFoldersAsync(null, "Trip/plan.md");

        folders["Trip/plan.md"].Should().NotBeNull().And.NotBe(theirs.Id);
    }

    [Fact]
    public async Task UploadFolder_severalAtOnce_shareTheSameFolders()
    {
        var uploads = await Task.WhenAll(Enumerable.Range(0, 4)
            .Select(i => CreateFoldersAsync(null, $"Trip/Days/{i}.md")));

        uploads.Select(folders => folders.Values.Single()).Distinct().Should().ContainSingle();
        (await LiveFolderCountAsync()).Should().Be(2);
    }

    [Fact]
    public async Task UploadFolder_intoADeletedFolder_isRefused()
    {
        var bin = await SeedDirectoryAsync(configure: b => b.WithDeletedAt(DateTime.UtcNow));

        var response = await Auth.PostAsJsonAsync("/api/directories/create-subtree",
            new { parentId = bin.Id, paths = new[] { "Trip/plan.md" } }, Ct);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await LiveFolderCountAsync()).Should().Be(0);
    }

    [Fact]
    public async Task StartUpload_ofTheSameContentUnderAnotherNameOrFolder_sendsIt()
    {
        await UploadFolderAsync(null, ("Trip/plan.md", "plan"));
        var folders = await CreateFoldersAsync(null, "Trip/plan.md", "Other/plan.md");

        (await StartAsync("plan", folders["Trip/plan.md"], "copy.md")).Skipped.Should().BeNull();
        (await StartAsync("plan", folders["Other/plan.md"], "plan.md")).Skipped.Should().BeNull();
        (await StartAsync("plan", null, "plan.md")).Skipped.Should().BeNull();
    }

    [Fact]
    public async Task StartUpload_withoutAName_isNeverSkipped()
    {
        await UploadFolderAsync(null, ("Trip/plan.md", "plan"));
        var folders = await CreateFoldersAsync(null, "Trip/plan.md");

        var started = await StartAsync("plan", folders["Trip/plan.md"], fileName: null);

        started.Skipped.Should().BeNull();
        started.UploadUrl.Should().NotBeNull();
    }

    [Fact]
    public async Task StartUpload_ofAFileInTheTrash_sendsIt()
    {
        await UploadFolderAsync(null, ("Trip/plan.md", "plan"));
        var file = await DbAsync(db => db.Files.SingleAsync(f => f.Name == "plan.md", Ct));
        using var delete = new HttpRequestMessage(HttpMethod.Delete, "/api/files/");
        delete.Content = JsonContent.Create(new { ids = new[] { file.Id } });
        (await Auth.SendAsync(delete, Ct)).EnsureSuccessStatusCode();

        (await StartAsync("plan", file.DirectoryId, "plan.md")).Skipped.Should().BeNull();
    }

    [Theory]
    [InlineData("plan")]
    [InlineData("a new plan")]
    public async Task StartUpload_overAnEncryptedFile_leavesItAlone(string content)
    {
        await SeedFileWithVersionAsync(f => f.WithName("plan.md"), v => v
            .WithIsEncrypted(true)
            .WithEncryptionIv(new byte[12])
            .WithEncryptionSalt(new byte[16])
            .WithIntegrityTag(new byte[16]));

        var started = await StartAsync(content, null, "plan.md");

        started.Skipped.Should().Be(UploadSkipReason.Encrypted);
        started.UploadUrl.Should().BeNull();
        (await StartAsync(content, null, fileName: null)).UploadUrl.Should().NotBeNull("it was picked on its own");
    }

    [Fact]
    public async Task StartUpload_ofAFileLeftInADeletedFolder_saysTheFolderIsGone()
    {
        var folder = await SeedDirectoryAsync(configure: b => b.WithDeletedAt(DateTime.UtcNow));
        await SeedFileWithVersionAsync(f => f.WithName("plan.md").WithDirectory(folder.Id),
            v => v.WithContentHash(Blake3Digest("plan"u8.ToArray())));

        var started = await StartAsync("plan", folder.Id, "plan.md");

        started.Skipped.Should().BeNull();
        started.Error.Should().Be("The upload destination was not found.");
    }

    [Fact]
    public async Task StartUpload_withANameThatCantBeStored_onlyFailsThatFile()
    {
        var results = await PostBatchAsync<StartedUpload>("/api/files/init-upload/batch",
            NewItem("one", null, "bad\0name.md"), NewItem("two", null, "good.md"));

        results[0].Error.Should().Be("The file name contains a character that can't be used.");
        results[1].UploadUrl.Should().NotBeNull(results[1].Error);
    }

    [Theory]
    [InlineData(false, 1, true)]
    [InlineData(false, 2, false)]
    [InlineData(true, 2, true)]
    public async Task StartUpload_skipsOnlyContentThatIsStoredOrOnItsWay(bool isPromoted, int attempts, bool isSkipped)
    {
        var hash = Blake3Digest("plan"u8.ToArray());
        var file = await SeedFileWithVersionAsync(f => f.WithName("plan.md"), v => v.WithContentHash(hash));
        await DbAsync(db => db.ContentObjects
            .Where(c => db.FileVersions.Any(v => v.FileId == file.Id && v.ContentObjectId == c.Id))
            .ExecuteUpdateAsync(set => set
                .SetProperty(c => c.IsPromoted, isPromoted)
                .SetProperty(c => c.PromotionAttempts, attempts), Ct));

        (await StartAsync("plan", null, "plan.md")).Skipped
            .Should().Be(isSkipped ? UploadSkipReason.Unchanged : null);
    }

    [Fact]
    public async Task SaveUpload_whileItsFolderIsBeingDeleted_waitsAndIsRefused()
    {
        var folder = await SeedDirectoryAsync(configure: b => b.WithName("Trip"));
        var uploadId = await SendAsync("plan", folder.Id);

        // The upload has already passed its first check when the delete commits.
        using var scope = Factory.Services.CreateScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        await unitOfWork.BeginTransactionAsync(Ct);
        await unitOfWork.Locks.LockTreeAsync(UserId, Ct);
        await unitOfWork.Directories.DeleteDirectoryTreeAsync(folder.Id, UserId, Ct);

        var saving = SaveAsync(uploadId, folder.Id, "plan.md");
        await WaitUntilBlockedAsync();
        await unitOfWork.CommitAsync(Ct);

        var saved = await saving;
        saved.Success.Should().BeFalse();
        saved.Error.Should().Be("The upload destination was not found.");
        (await LiveFilesAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task DeleteFolder_whileAnUploadIsBeingSaved_waitsAndTakesTheFileWithIt()
    {
        var folder = await SeedDirectoryAsync(configure: b => b.WithName("Trip"));

        using var scope = Factory.Services.CreateScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        await unitOfWork.BeginTransactionAsync(Ct);
        await unitOfWork.Locks.LockTreeSharedAsync(UserId, Ct);

        // Another save goes ahead, because saves don't wait for each other.
        var uploadId = await SendAsync("plan", folder.Id);
        (await SaveAsync(uploadId, folder.Id, "plan.md")).Success.Should().BeTrue();

        var deleting = Auth.DeleteAsync($"/api/directories/{folder.Id}?force=true", Ct);
        await WaitUntilBlockedAsync();
        await unitOfWork.CommitAsync(Ct);

        (await deleting).IsSuccessStatusCode.Should().BeTrue();
        (await LiveFilesAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task KeepBoth_nameOfATrashedFile_isFree()
    {
        await SeedFileWithVersionAsync(f => f.WithName("photo.png").WithDeletedAt(DateTime.UtcNow));

        var first = await SaveAsync(await SendAsync("one", null), null, "photo.png", NameTakenAction.KeepBoth);
        var second = await SaveAsync(await SendAsync("two", null), null, "photo.png", NameTakenAction.KeepBoth);

        first.Success.Should().BeTrue(first.Error);
        second.Success.Should().BeTrue(second.Error);
        (await LiveFilesAsync()).Should().BeEquivalentTo("photo.png v1", "photo 2.png v1");
    }
}
