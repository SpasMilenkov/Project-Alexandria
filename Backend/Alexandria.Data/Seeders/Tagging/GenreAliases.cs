using System.Text.Json;

namespace Alexandria.Data.Seeders.Tagging;

/// <summary>
/// Genre names as files spell them, mapped to the <c>Tag.ExternalKey</c> of a seeded genre. A null
/// value marks a name that gets no tag. Ordinary synonyms are generated from Wikidata by
/// <c>scripts/generate-genre-aliases.py</c>; <c>genre-aliases.json</c> holds our own calls.
/// </summary>
public static class GenreAliases
{
    private const string GeneratedResource = "Alexandria.Data.Seeders.Tagging.genre-aliases.wikidata.json";
    private const string ManualResource = "Alexandria.Data.Seeders.Tagging.genre-aliases.json";

    private static readonly Lazy<IReadOnlyList<KeyValuePair<string, string?>>> Aliases =
        new(() => [.. LoadGenerated(), .. LoadManual()]);

    /// <summary>In order of precedence: a later entry overrides an earlier one for the same name.</summary>
    public static IReadOnlyList<KeyValuePair<string, string?>> All => Aliases.Value;

    // Grouped by genre, which keeps the generated file reviewable
    private static List<KeyValuePair<string, string?>> LoadGenerated()
    {
        using var document = Open(GeneratedResource);

        return document.RootElement
            .GetProperty("aliases")
            .EnumerateObject()
            .SelectMany(genre => genre.Value.EnumerateArray(),
                (genre, name) => KeyValuePair.Create(name.GetString()!, (string?)genre.Name))
            .ToList();
    }

    private static List<KeyValuePair<string, string?>> LoadManual()
    {
        using var document = Open(ManualResource);

        return document.RootElement
            .GetProperty("aliases")
            .EnumerateObject()
            .Select(alias => KeyValuePair.Create(alias.Name, alias.Value.GetString()))
            .ToList();
    }

    private static JsonDocument Open(string resourceName)
    {
        using var stream = typeof(GenreAliases).Assembly.GetManifestResourceStream(resourceName)
                           ?? throw new InvalidOperationException($"Embedded resource '{resourceName}' not found.");

        return JsonDocument.Parse(stream);
    }
}
