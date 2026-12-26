using Alexandria.Common.Config;
using Alexandria.Data.Models;
using Alexandria.Data.Models.Enumerators;
using Alexandria.Data.Seeders;
using Alexandria.Repositories;
using Alexandria.Services.Storage.AutoTagging;
using Alexandria.Tests.Common.Builders;
using Alexandria.Tests.Common.Fixtures;
using AwesomeAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Alexandria.Tests.Integration.Storage;

/// <summary>
/// Moving a subgenre to another parent has to reach tags and songs an install already has.
/// </summary>
[Collection("Database")]
public class GenreParentCorrectionTests(DatabaseFixture fixture) : IAsyncLifetime
{
    private const string Ethereal = "Rock---Ethereal";
    private const string ModernClassical = "Electronic---Modern Classical";
    private const string SameNameClassical = "Classical---Classical";

    private readonly Guid _userId = Guid.NewGuid();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await using (var db = fixture.CreateDbContext())
        {
            db.Users.Add(new UserBuilder().WithId(_userId).Build());
            db.Users.Add(new UserBuilder().WithId(SystemConfig.SystemId).Build());
            await db.SaveChangesAsync(Ct);
        }

        await SeedTaxonomyAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await fixture.ResetAsync();
    }

    [Fact]
    public async Task Seed_moves_existing_subgenres_to_their_corrected_parent()
    {
        await RestoreDiscogsParentsAsync();
        var changedBefore = await GenresChangedAtAsync();

        await SeedTaxonomyAsync();

        var tags = await TagsByKeyAsync();
        tags[Ethereal].ParentId.Should().Be(tags["Electronic"].Id);
        tags[Ethereal].Icon.Should().Be(tags["Electronic"].Icon);
        tags[Ethereal].Color.Should().Be(tags["Electronic"].Color);
        tags[ModernClassical].ParentId.Should().Be(tags["Classical"].Id);
        tags["Rock---Dream Pop"].ParentId.Should().Be(tags["Rock"].Id);
        (await GenresChangedAtAsync()).Should().BeAfter(changedBefore!.Value);
    }

    [Fact]
    public async Task Seed_that_moves_nothing_leaves_the_change_time_alone()
    {
        var changedBefore = await GenresChangedAtAsync();

        await SeedTaxonomyAsync();

        (await GenresChangedAtAsync()).Should().Be(changedBefore);
    }

    [Fact]
    public async Task Parent_names_follow_the_corrections()
    {
        await using var db = fixture.CreateDbContext();

        var parents = await new TagRepository(db).GetGenreParentNamesAsync(
            [Ethereal, "Rock---Dream Pop", "Rock---Not A Genre"], Ct);

        parents.Should().BeEquivalentTo(new Dictionary<string, string>
        {
            [Ethereal] = "Electronic",
            ["Rock---Dream Pop"] = "Rock",
        });
    }

    [Fact]
    public async Task Song_tagged_before_the_correction_is_found_until_it_is_synced_again()
    {
        await RestoreDiscogsParentsAsync();
        var song = await SeedFileAsync(
            Auto(Ethereal), Auto("Rock"), Auto(SameNameClassical), Auto("Classical"),
            Auto(ModernClassical), Auto("Electronic"));
        await SeedTaxonomyAsync();

        var outdatedBefore = await OutdatedAsync();
        var genres = await ApplyDerivedGenresAsync(song, new EssentiaGenrePayload
        {
            Backbone = "maest",
            Predictions =
            [
                new EssentiaGenrePrediction { Label = Ethereal, Score = 0.2245 },
                new EssentiaGenrePrediction { Label = SameNameClassical, Score = 0.1400 },
                new EssentiaGenrePrediction { Label = ModernClassical, Score = 0.1278 },
                new EssentiaGenrePrediction { Label = "Electronic---Ambient", Score = 0.1274 },
                new EssentiaGenrePrediction { Label = "Classical---Contemporary", Score = 0.1097 },
            ],
        });

        outdatedBefore.Should().Equal(song);
        genres.Should().BeEquivalentTo(["Electronic", Ethereal, "Classical", ModernClassical]);
        (await OutdatedAsync()).Should().BeEmpty();
    }

    [Fact]
    public async Task Outdated_lists_each_kind_of_misfit_and_nothing_else()
    {
        var parentAlone = await SeedFileAsync(Auto("Rock"));
        var subgenreAlone = await SeedFileAsync(Auto(Ethereal));
        var repeatedName = await SeedFileAsync(Auto("Reggae"), Auto("Reggae---Reggae"));
        await SeedFileAsync(Auto(Ethereal), Auto("Electronic"));
        await SeedFileAsync(Auto("Classical"));
        await SeedFileAsync(Auto(Ethereal), ("Electronic", TagSource.Suppressed));
        await SeedFileAsync(("Rock", TagSource.User));
        await SeedFileAsync(("Reggae", TagSource.Suppressed), Auto("Reggae---Reggae"));

        var outdated = await OutdatedAsync();

        outdated.Should().BeEquivalentTo([parentAlone, subgenreAlone, repeatedName]);
    }

    private static (string Key, TagSource Source) Auto(string key) => (key, TagSource.Auto);

    private async Task SeedTaxonomyAsync()
    {
        await using var db = fixture.CreateDbContext();
        await new TagSeeder(db, NullLogger<TagSeeder>.Instance).SeedAsync(Ct);
    }

    // How the tags look on an install seeded before the corrections existed
    private async Task RestoreDiscogsParentsAsync()
    {
        await using var db = fixture.CreateDbContext();
        var tags = await db.Tags.Where(t => t.ExternalKey != null).ToDictionaryAsync(t => t.ExternalKey!, Ct);

        MoveTo(tags[Ethereal], tags["Rock"]);
        MoveTo(tags[ModernClassical], tags["Electronic"]);
        await db.SaveChangesAsync(Ct);
    }

    private static void MoveTo(Tag tag, Tag parent)
    {
        tag.ParentId = parent.Id;
        tag.Icon = parent.Icon;
        tag.Color = parent.Color;
    }

    private async Task<Dictionary<string, Tag>> TagsByKeyAsync()
    {
        await using var db = fixture.CreateDbContext();

        return await db.Tags
            .AsNoTracking()
            .Where(t => t.ExternalKey != null)
            .ToDictionaryAsync(t => t.ExternalKey!, Ct);
    }

    private async Task<DateTime?> GenresChangedAtAsync()
    {
        await using var db = fixture.CreateDbContext();

        return await new TagRepository(db).GetGenreTaxonomyChangedAtAsync(Ct);
    }

    private async Task<IReadOnlyList<Guid>> OutdatedAsync()
    {
        await using var db = fixture.CreateDbContext();

        return await new TagRepository(db).GetFilesWithOutdatedGenreTagsAsync(Ct);
    }

    private async Task<IReadOnlyList<string>> ApplyDerivedGenresAsync(Guid fileId, EssentiaGenrePayload payload)
    {
        var taxonomy = await TagsByKeyAsync();
        var derived = AutoTagDeriver.DeriveGenre(payload, taxonomy, new GenreTaggingOptions());
        var tagIds = derived.Candidates.Select(c => c.TagId).ToHashSet();
        var keys = taxonomy.Where(t => tagIds.Contains(t.Value.Id)).Select(t => t.Key).ToList();

        await using var db = fixture.CreateDbContext();
        await db.FileTags.Where(ft => ft.FileId == fileId).ExecuteDeleteAsync(Ct);
        db.FileTags.AddRange(keys.Select(key => FileTag(fileId, taxonomy[key].Id, TagSource.Auto)));
        await db.SaveChangesAsync(Ct);

        return keys;
    }

    private async Task<Guid> SeedFileAsync(params (string Key, TagSource Source)[] tags)
    {
        var taxonomy = await TagsByKeyAsync();
        var file = new FileBuilder().WithOwner(_userId).WithMimeType("audio/mpeg").Build();

        await using var db = fixture.CreateDbContext();
        db.Files.Add(file);
        db.FileTags.AddRange(tags.Select(tag => FileTag(file.Id, taxonomy[tag.Key].Id, tag.Source)));
        await db.SaveChangesAsync(Ct);

        return file.Id;
    }

    private static FileTag FileTag(Guid fileId, Guid tagId, TagSource source) => new()
    {
        FileId = fileId,
        TagId = tagId,
        Source = source,
        Confidence = source == TagSource.Auto ? 0.2 : null,
        CreatedAt = DateTime.UtcNow,
    };
}
