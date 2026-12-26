using System.Net;
using System.Net.Http.Json;
using Alexandria.Api.Features.Settings.Sidebar;
using Alexandria.Tests.Common.Fixtures;
using AwesomeAssertions;
using Xunit;

namespace Alexandria.Tests.Integration.FullStack.Settings;

public class SidebarSettingsTests(AlexandriaFixture fixture) : FullStackTestBase(fixture)
{
    private const string Url = "/api/settings/sidebar";

    private static async Task<List<string>> GetPinsAsync(HttpClient client)
    {
        var settings = await client.GetFromJsonAsync<GetSidebarSettingsResponse>(Url,
            TestContext.Current.CancellationToken);

        return settings!.PinnedPages;
    }

    private Task<HttpResponseMessage> PutAsync(object body) =>
        Auth.PutAsJsonAsync(Url, body, TestContext.Current.CancellationToken);

    [Fact]
    public async Task Pins_savedList_keepsItsOrderAndBelongsToOneUser()
    {
        (await GetPinsAsync(Auth)).Should().BeEmpty();

        (await PutAsync(new { pinnedPages = new[] { "/notes", "/gallery" } })).StatusCode
            .Should().Be(HttpStatusCode.OK);
        (await PutAsync(new { pinnedPages = new[] { "/streaming/music", "/notes" } })).StatusCode
            .Should().Be(HttpStatusCode.OK);

        (await GetPinsAsync(Auth)).Should().Equal("/streaming/music", "/notes");

        var (other, _) = await CreateOtherUserAsync();
        using var otherClient = other;
        (await GetPinsAsync(otherClient)).Should().BeEmpty();
    }

    [Fact]
    public async Task Pins_invalidList_isRefusedAndKeepsTheSavedOne()
    {
        await PutAsync(new { pinnedPages = new[] { "/notes" } });

        object[] invalid =
        [
            new { },
            new { pinnedPages = new[] { "/gallery", "/gallery" } },
            new { pinnedPages = new[] { "https://example.test" } },
            new { pinnedPages = new string?[] { null } },
            new { pinnedPages = new[] { "/" + new string('a', 200) } },
            new { pinnedPages = Enumerable.Range(0, 101).Select(i => $"/page-{i}") },
        ];

        foreach (var body in invalid)
            (await PutAsync(body)).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        (await GetPinsAsync(Auth)).Should().Equal("/notes");
    }
}
