using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Alexandria.Api.Features.Storage.Directories.CopyDirectory;
using Alexandria.Tests.Common.Fixtures;
using AwesomeAssertions;
using Xunit;

namespace Alexandria.Tests.Integration.FullStack.ExceptionHandling;

public class ExceptionHandlingTests(AlexandriaFixture fixture) : FullStackTestBase(fixture)
{
    [Fact]
    public async Task Copy_directory_to_missing_destination_returns_empty_not_found()
    {
        var directory = await SeedDirectoryAsync();

        var response = await Auth.PostAsJsonAsync("/api/directories/copy",
            new CopyDirectoryRequest { DirectoryId = directory.Id, DestinationId = Guid.NewGuid() },
            TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Should().BeEmpty();
    }

    [Fact]
    public async Task Copy_missing_files_returns_not_found()
    {
        var response = await Auth.PostAsJsonAsync("/api/files/copy",
            new { fileIds = new[] { Guid.NewGuid() } }, TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Delete_directory_with_contents_without_force_returns_conflict()
    {
        var directory = await SeedDirectoryAsync();
        await SeedDirectoryAsync(directory.Id);

        var response = await Auth.DeleteAsync($"/api/directories/{directory.Id}",
            TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await ErrorMessagesAsync(response)).Should().ContainSingle();
    }

    [Fact]
    public async Task Creating_a_taken_tag_name_returns_conflict_tied_to_the_name()
    {
        var tag = new { name = "Duplicate", icon = "i-lucide-tag", color = "#FFA500" };
        var first = await Auth.PostAsJsonAsync("/api/tags", tag, TestContext.Current.CancellationToken);
        first.StatusCode.Should().Be(HttpStatusCode.OK);

        var second = await Auth.PostAsJsonAsync("/api/tags", tag, TestContext.Current.CancellationToken);

        second.StatusCode.Should().Be(HttpStatusCode.Conflict);
        var errors = await ErrorsAsync(second);
        errors.Keys.Should().ContainSingle(key => key.Equals("name", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Deleting_another_users_tag_returns_not_found()
    {
        var (other, _) = await CreateOtherUserAsync();
        var created = await other.PostAsJsonAsync("/api/tags",
            new { name = "Theirs", icon = "i-lucide-tag", color = "#FFA500" },
            TestContext.Current.CancellationToken);
        var tagId = (await created.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken))
            .GetProperty("id").GetGuid();

        var response = await Auth.DeleteAsync($"/api/tags/{tagId}", TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    private static async Task<Dictionary<string, string[]>> ErrorsAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(TestContext.Current.CancellationToken);

        return body.GetProperty("errors").Deserialize<Dictionary<string, string[]>>()!;
    }

    private static async Task<IReadOnlyList<string>> ErrorMessagesAsync(HttpResponseMessage response) =>
        [.. (await ErrorsAsync(response)).Values.SelectMany(messages => messages)];
}