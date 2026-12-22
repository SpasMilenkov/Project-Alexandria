using System.Net;
using System.Net.Http.Json;
using Alexandria.Dto.Files;
using Alexandria.Tests.Common.Fixtures;
using AwesomeAssertions;
using Xunit;

namespace Alexandria.Tests.Integration.FullStack.Files;

public class GetPreviewByVersionIdTests(AlexandriaFixture fixture) : FullStackTestBase(fixture)
{
    private static string Route(Guid fileId, Guid? versionId) => $"/api/files/{fileId}/versions/{versionId}/preview";

    [Fact]
    public async Task FileWithNoPreview_Returns200WithEmptyResult()
    {
        var ct = TestContext.Current.CancellationToken;
        var file = await SeedFileWithVersionAsync(fb => fb.WithHasPreview(false));

        var response = await Auth.GetAsync(Route(file.Id, file.CurrentVersionId), ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var preview = await response.Content.ReadFromJsonAsync<PreviewResultDto>(ct);
        preview.Should().Be(new PreviewResultDto(null, null));
    }

    [Fact]
    public async Task Unauthenticated_Returns401()
    {
        var file = await SeedFileWithVersionAsync();

        var response = await Anon.GetAsync(Route(file.Id, file.CurrentVersionId),
            TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
