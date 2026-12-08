using System.Net;
using System.Net.Http.Json;
using Alexandria.Api.Features.Storage.Files.CopyFiles;
using Alexandria.Data.Context;
using Alexandria.Dto.Files;
using Alexandria.Tests.Common.Fixtures;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Alexandria.Tests.Integration.FullStack.Files;

public class FileFavoritesTests(AlexandriaFixture fixture) : FullStackTestBase(fixture)
{
    private const string BulkRoute = "/api/favorites/bulk";

    [Fact]
    public async Task SetFavorite_repeated_requests_preserve_state_and_modified_date()
    {
        var updatedAt = new DateTime(2026, 10, 1, 12, 0, 0, DateTimeKind.Utc);
        var file = await SeedFileWithVersionAsync(fb => fb.WithUpdatedAt(updatedAt));

        foreach (var isStarred in new[] { true, true, false, false })
        {
            var response = await Auth.PatchAsJsonAsync($"/api/files/{file.Id}/favorite",
                new { isStarred }, TestContext.Current.CancellationToken);

            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var body = await response.Content.ReadFromJsonAsync<FileFavoriteResponse>(
                TestContext.Current.CancellationToken);
            body.Should().Be(new FileFavoriteResponse(file.Id, isStarred));

            var detail = await Auth.GetFromJsonAsync<FileResult>($"/api/files/{file.Id}",
                TestContext.Current.CancellationToken);
            detail!.IsStarred.Should().Be(isStarred);
            detail.UpdatedAt.Should().Be(updatedAt);
        }
    }

    [Fact]
    public async Task SetFavorite_foreign_deleted_or_missing_file_returns_not_found()
    {
        var (_, otherId) = await CreateOtherUserAsync();
        var foreign = await SeedFileWithVersionAsync(fb => fb.WithOwner(otherId));
        var deleted = await SeedFileWithVersionAsync(fb => fb.WithDeletedAt(DateTime.UtcNow));

        foreach (var id in new[] { foreign.Id, deleted.Id, Guid.NewGuid() })
        {
            var response = await Auth.PatchAsJsonAsync($"/api/files/{id}/favorite",
                new { isStarred = true }, TestContext.Current.CancellationToken);

            response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AlexandriaDbContext>();
        (await db.Files.AnyAsync(f => f.IsStarred, TestContext.Current.CancellationToken))
            .Should().BeFalse();
    }

    [Fact]
    public async Task SetFavorite_missing_state_and_anonymous_requests_are_rejected()
    {
        var file = await SeedFileWithVersionAsync();
        var route = $"/api/files/{file.Id}/favorite";

        var missing = await Auth.PatchAsJsonAsync(route, new { }, TestContext.Current.CancellationToken);
        var anonymous = await Anon.PatchAsJsonAsync(route, new { isStarred = true },
            TestContext.Current.CancellationToken);

        missing.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        anonymous.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Search_favorites_are_owner_scoped_and_exclude_trash()
    {
        var (_, otherId) = await CreateOtherUserAsync();
        var favorite = await SeedFileWithVersionAsync(fb => fb.WithStarred());
        await SeedFileWithVersionAsync();
        await SeedFileWithVersionAsync(fb => fb.WithStarred().WithOwner(otherId));
        await SeedFileWithVersionAsync(fb => fb.WithStarred().WithDeletedAt(DateTime.UtcNow));

        var starred = await Auth.GetFromJsonAsync<PaginatedResult<FileResult>>(
            "/api/files/search?isStarred=true", TestContext.Current.CancellationToken);
        var unfiltered = await Auth.GetFromJsonAsync<PaginatedResult<FileResult>>(
            "/api/files/search?isStarred=false", TestContext.Current.CancellationToken);

        starred!.TotalCount.Should().Be(1);
        starred.Items.Should().ContainSingle(f => f.FileId == favorite.Id && f.IsStarred);
        unfiltered!.TotalCount.Should().Be(2);
    }

    [Fact]
    public async Task Bulk_mixed_selection_is_added_and_removed_together()
    {
        var file = await SeedFileWithVersionAsync(fb => fb.WithStarred());
        var otherFile = await SeedFileWithVersionAsync();
        var directory = await SeedDirectoryAsync();

        foreach (var isStarred in new[] { true, false })
        {
            var response = await Auth.PatchAsJsonAsync(BulkRoute,
                new { fileIds = new[] { file.Id, otherFile.Id }, directoryIds = new[] { directory.Id }, isStarred },
                TestContext.Current.CancellationToken);

            response.StatusCode.Should().Be(HttpStatusCode.NoContent);

            using var scope = Factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AlexandriaDbContext>();
            (await db.Files.CountAsync(f => f.IsStarred == isStarred, TestContext.Current.CancellationToken))
                .Should().Be(2);
            (await db.Directories.CountAsync(d => d.IsStarred == isStarred, TestContext.Current.CancellationToken))
                .Should().Be(1);
        }
    }

    [Fact]
    public async Task Bulk_with_a_foreign_folder_saves_nothing()
    {
        var (_, otherId) = await CreateOtherUserAsync();
        var file = await SeedFileWithVersionAsync();
        var foreign = await SeedDirectoryAsync(configure: builder => builder.WithOwner(otherId));

        var response = await Auth.PatchAsJsonAsync(BulkRoute,
            new { fileIds = new[] { file.Id }, directoryIds = new[] { foreign.Id }, isStarred = true },
            TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AlexandriaDbContext>();
        (await db.Files.AnyAsync(f => f.IsStarred, TestContext.Current.CancellationToken))
            .Should().BeFalse();
        (await db.Directories.AnyAsync(d => d.IsStarred, TestContext.Current.CancellationToken))
            .Should().BeFalse();
    }

    [Fact]
    public async Task Bulk_empty_duplicate_or_stateless_requests_are_rejected()
    {
        var id = Guid.NewGuid();
        object[] requests =
        [
            new { isStarred = true },
            new { fileIds = new[] { id, id }, isStarred = true },
            new { fileIds = new[] { id } },
        ];

        foreach (var request in requests)
        {
            var response = await Auth.PatchAsJsonAsync(BulkRoute, request, TestContext.Current.CancellationToken);

            response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        }
    }

    [Fact]
    public async Task Copy_of_a_favorite_is_not_a_favorite()
    {
        var file = await SeedFileWithVersionAsync(fb => fb.WithStarred());
        var destination = await SeedDirectoryAsync();

        var response = await Auth.PostAsJsonAsync("/api/files/copy",
            new CopyFilesRequest { FileIds = [file.Id], DestinationId = destination.Id },
            TestContext.Current.CancellationToken);
        response.StatusCode.Should().Be(HttpStatusCode.OK);

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AlexandriaDbContext>();
        var copy = await db.Files.SingleAsync(f => f.DirectoryId == destination.Id,
            TestContext.Current.CancellationToken);

        copy.IsStarred.Should().BeFalse();
    }
}
