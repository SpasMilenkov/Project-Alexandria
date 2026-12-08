using System.Net;
using System.Net.Http.Json;
using Alexandria.Dto.Files;
using Alexandria.Tests.Common.Fixtures;
using AwesomeAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Xunit;

namespace Alexandria.Tests.Integration.FullStack.Files;

public class GetPreviewByIdTests(AlexandriaFixture fixture) : FullStackTestBase(fixture)
{
    private static string Route(Guid id) => $"/api/files/{id}/preview";

    [Fact]
    public async Task FileWithNoPreview_RedirectsToItsVersion_WhichReturns200()
    {
        var ct = TestContext.Current.CancellationToken;
        var file = await SeedFileWithVersionAsync(fb => fb.WithHasPreview(false));

        // The test client drops the bearer token when it follows a redirect, so each hop is
        // requested on its own.
        using var client = Factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Authorization = Auth.DefaultRequestHeaders.Authorization;

        var redirect = await client.GetAsync(Route(file.Id), ct);

        redirect.StatusCode.Should().Be(HttpStatusCode.Redirect);
        redirect.Headers.Location!.ToString().Should()
            .Be($"/api/files/{file.Id}/versions/{file.CurrentVersionId}/preview");

        var response = await client.GetAsync(redirect.Headers.Location, ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var preview = await response.Content.ReadFromJsonAsync<PreviewResultDto>(ct);
        preview.Should().Be(new PreviewResultDto(null, null));
    }

    [Fact]
    public async Task NonExistentFile_Returns404()
    {
        var response = await Auth.GetAsync(Route(Guid.NewGuid()), TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Unauthenticated_Returns401()
    {
        var file = await SeedFileWithVersionAsync();

        var response = await Anon.GetAsync(Route(file.Id), TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}