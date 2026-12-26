using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Alexandria.Common.Config;
using Alexandria.Data.Context;
using Alexandria.Data.Models;
using Alexandria.Data.Seeders;
using Alexandria.Tests.Common.Builders;
using Alexandria.Tests.Common.Fixtures;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Alexandria.Tests.Integration.FullStack.Files;

public class GetFileEnrichmentTests(AlexandriaFixture fixture) : FullStackTestBase(fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Enrichment_names_the_genre_each_label_is_filed_under()
    {
        await SeedTaxonomyAsync();
        var song = await SeedFileWithVersionAsync(f => f.WithName("song.mp3").WithMimeType("audio/mpeg"));
        await SeedEnrichmentAsync(song.Id, "essentia-genre-maest",
            """
            {"backbone":"maest","predictions":[{"label":"Rock---Ethereal","score":0.22},{"label":"Rock---Dream Pop","score":0.14}]}
            """);
        await SeedEnrichmentAsync(song.Id, "essentia-mood", """{"mood_sad":{"sad":0.9,"non_sad":0.1}}""");

        var response = await Auth.GetAsync($"/api/files/{song.Id}/enrichment", Ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        body.GetProperty("enrichments").GetArrayLength().Should().Be(2);
        body.GetProperty("genreParents").Deserialize<Dictionary<string, string>>().Should().BeEquivalentTo(
            new Dictionary<string, string>
            {
                ["Rock---Ethereal"] = "Electronic",
                ["Rock---Dream Pop"] = "Rock",
            });
    }

    private async Task SeedTaxonomyAsync()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AlexandriaDbContext>();

        if (!await db.Users.AnyAsync(u => u.Id == SystemConfig.SystemId, Ct))
        {
            db.Users.Add(new UserBuilder().WithId(SystemConfig.SystemId).Build());
            await db.SaveChangesAsync(Ct);
        }

        await scope.ServiceProvider.GetRequiredService<TagSeeder>().SeedAsync(Ct);
    }

    private async Task SeedEnrichmentAsync(Guid fileId, string analyzer, string payload)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AlexandriaDbContext>();

        db.Set<FileEnrichment>().Add(new FileEnrichment
        {
            FileId = fileId,
            Analyzer = analyzer,
            Version = "test",
            PayloadJson = payload,
            CreatedAt = DateTime.UtcNow,
        });
        await db.SaveChangesAsync(Ct);
    }
}
