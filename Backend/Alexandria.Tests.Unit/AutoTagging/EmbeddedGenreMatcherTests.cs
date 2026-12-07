using System.Text.Json;
using Alexandria.Data.Models;
using Alexandria.Data.Models.Enumerators;
using Alexandria.Data.Seeders;
using Alexandria.Data.Seeders.Tagging;
using Alexandria.Services.Storage.AutoTagging;
using Alexandria.Tests.Common.Builders;
using AwesomeAssertions;

namespace Alexandria.Tests.Unit.AutoTagging;

/// <summary>Runs against the shipped taxonomy and aliases, since the data is most of the behavior.</summary>
public class EmbeddedGenreMatcherTests
{
    private static readonly IReadOnlyList<Tag> Taxonomy = LoadTaxonomy();

    private readonly EmbeddedGenreMatcher _sut = new(Taxonomy, GenreAliases.All);

    [Theory]
    [InlineData("Rock", "Rock")]
    [InlineData("techno", "Electronic", "Electronic---Techno")]
    [InlineData("K Pop", "Pop", "Pop---K-pop")]
    [InlineData("Reggaetón", "Latin", "Latin---Reggaeton")]
    [InlineData("Hip-Hop", "Hip Hop")]
    [InlineData("Classical", "Classical")]
    public void Match_ignores_spelling_and_adds_the_parent(string genre, params string[] expected)
    {
        Keys(genre).Should().BeEquivalentTo(expected);
    }

    [Theory]
    [InlineData("Funk / Soul", "Funk / Soul")]
    [InlineData("Folk, World, & Country", "Folk, World, & Country")]
    [InlineData("Hip-Hop/Rap", "Hip Hop")]
    [InlineData("House; Techno", "Electronic", "Electronic---House", "Electronic---Techno")]
    [InlineData("R&B/Soul", "Funk / Soul", "Funk / Soul---Contemporary R&B", "Funk / Soul---Soul")]
    [InlineData("Funk / Soul; Jazz", "Funk / Soul", "Jazz")]
    [InlineData("Rock, Nonsense", "Rock")]
    [InlineData("Folk, World & Country", "Folk, World, & Country")]
    [InlineData("Jazz-Rock", "Jazz", "Jazz---Jazz-Rock")]
    [InlineData("Jazz;Rock", "Jazz", "Rock")]
    [InlineData("Jazz/Rock", "Jazz", "Rock")]
    [InlineData("Funk;Soul", "Funk / Soul", "Funk / Soul---Funk", "Funk / Soul---Soul")]
    [InlineData("Techno, Trance", "Electronic", "Electronic---Techno", "Electronic---Trance")]
    public void Match_splits_lists_without_merging_or_breaking_names(string genre, params string[] expected)
    {
        Keys(genre).Should().BeEquivalentTo(expected);
    }

    [Theory]
    [InlineData("Drum & Bass", "Electronic", "Electronic---Drum n Bass")]
    [InlineData("Disco", "Funk / Soul", "Funk / Soul---Disco")]
    [InlineData("Psychedelic", "Rock", "Rock---Psychedelic Rock")]
    [InlineData("Melodeath", "Rock", "Rock---Melodic Death Metal")]
    [InlineData("Soul Music", "Funk / Soul", "Funk / Soul---Soul")]
    [InlineData("OST", "Stage & Screen", "Stage & Screen---Soundtrack")]
    public void Match_uses_aliases(string genre, params string[] expected)
    {
        Keys(genre).Should().BeEquivalentTo(expected);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    [InlineData("???")]
    [InlineData("Music")]
    [InlineData("Singer/Songwriter")]
    [InlineData("Instrumental")]
    [InlineData("Hardcore")]
    [InlineData("Metal")]
    [InlineData("Concert Music")]
    public void Match_unknown_or_vague_genre_matches_nothing(string? genre)
    {
        _sut.Match(genre).Should().BeEmpty();
    }

    [Fact]
    public void Aliases_all_point_at_a_seeded_genre()
    {
        var keys = Taxonomy.Select(tag => tag.ExternalKey).ToHashSet();

        GenreAliases.All.Select(alias => alias.Value)
            .Where(key => key is not null)
            .Should().OnlyContain(key => keys.Contains(key));
    }

    [Fact]
    public void Match_later_alias_overrides_an_earlier_one_spelled_differently()
    {
        var sut = new EmbeddedGenreMatcher(Taxonomy,
        [
            KeyValuePair.Create<string, string?>("melo-death", "Rock---Melodic Death Metal"),
            KeyValuePair.Create<string, string?>("Melodeath", null),
        ]);

        sut.Match("melodeath").Should().BeEmpty();
    }

    private IEnumerable<string?> Keys(string genre)
    {
        var matches = _sut.Match(genre);

        return Taxonomy.Where(tag => matches.Contains(tag.Id)).Select(tag => tag.ExternalKey);
    }

    private static List<Tag> LoadTaxonomy()
    {
        using var stream = typeof(TagSeeder).Assembly
            .GetManifestResourceStream("Alexandria.Data.Seeders.Tagging.tagging-taxonomy.json")!;
        using var document = JsonDocument.Parse(stream);

        var parents = document.RootElement.GetProperty("genreParents").EnumerateArray()
            .Select(name => name.GetString()!)
            .ToDictionary(name => name, name => GenreTag(name, name, null));

        var children = document.RootElement.GetProperty("genreLabels").EnumerateArray()
            .Select(label => label.GetString()!)
            .Select(label =>
            {
                var parts = label.Split("---", 2);
                return GenreTag(parts[1], label, parents[parts[0]].Id);
            });

        return [.. parents.Values, .. children];
    }

    private static Tag GenreTag(string name, string externalKey, Guid? parentId) => new TagBuilder()
        .WithName(name)
        .WithExternalKey(externalKey)
        .WithFacet(TagFacet.Genre)
        .WithParent(parentId)
        .Build();
}
