using System.Text.Json;
using System.Text.Json.Serialization;
using Alexandria.Common.Config;
using Alexandria.Common.Seeding;
using Alexandria.Data.Context;
using Alexandria.Data.Models;
using Alexandria.Data.Models.Enumerators;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Alexandria.Data.Seeders;

/// <summary>
/// Seeds the auto-tagging taxonomy, owned by the system account, exactly once and
/// idempotently on <see cref="Tag.ExternalKey"/>. Source of truth is the embedded
/// <c>Seeders/Tagging/tagging-taxonomy.json</c> resource, generated from the MAEST
/// model metadata (<c>discogs-maest-30s-pw-519l-2</c>) plus the mood composite
/// <c>{axis}:{pole}</c> keys. Expected seed: 15 parents + 519 genre children +
/// 8 mood tags = 542 rows.
///
/// Descriptions come from <c>Seeders/Tagging/tag-descriptions.json</c>, keyed by
/// <see cref="Tag.ExternalKey"/>. They are re-synced onto existing system tags on every
/// run, because users cannot edit system tags and wording changes must reach installs
/// that were seeded earlier.
///
/// Conventions (presentation, not taxonomy):
///   - Genre parents: unique Icon per parent (see <see cref="GenreParentIcons"/>) and a
///     unique Color per parent (see <see cref="GenrePalette"/>), both by parent order.
///   - Genre children: inherit the parent's Icon/Color; <c>Name</c> is the child part of
///     the discogs label (after the first <c>---</c>); <c>ExternalKey</c> is the full label;
///     <c>ParentId</c> points at the parent named in the label, unless
///     <c>genreParentCorrections</c> files the label elsewhere. Parents are re-synced on
///     every run too, so a new correction reaches existing installs.
///   - Mood tags: Icon/Color from <see cref="MoodPresentation"/>, keyed by <c>ExternalKey</c>.
///   - All rows: <c>Facet</c> = <see cref="TagFacet.Genre"/>/<see cref="TagFacet.Mood"/>,
///     <c>OwnerId</c> and <c>UpdatedBy</c> = <see cref="SystemConfig.SystemId"/>.
/// </summary>
public class TagSeeder(
    AlexandriaDbContext dbContext,
    ILogger<TagSeeder> logger) : ISeeder
{
    private const string TaxonomyResource = "Alexandria.Data.Seeders.Tagging.tagging-taxonomy.json";
    private const string DescriptionsResource = "Alexandria.Data.Seeders.Tagging.tag-descriptions.json";

    private static readonly string[] GenrePalette =
    [
        "#EF4444", "#F97316", "#F59E0B", "#EAB308", "#84CC16",
        "#22C55E", "#10B981", "#14B8A6", "#0EA5E9", "#3B82F6",
        "#6366F1", "#8B5CF6", "#A855F7", "#D946EF", "#EC4899",
    ];

    // One unique icon per genre parent (aligned with GenrePalette by index)
    private static readonly string[] GenreParentIcons =
    [
        "heart", "flag", "star", "document", "settings",
        "location", "group", "message", "clock", "bell",
        "folder", "tag", "link", "alert", "video",
    ];

    private static readonly Dictionary<string, (string Icon, string Color)> MoodPresentation = new()
    {
        ["mood_aggressive:aggressive"] = ("alert", "#EF4444"),
        ["mood_happy:happy"] = ("heart", "#F59E0B"),
        ["mood_party:party"] = ("star", "#8B5CF6"),
        ["mood_relaxed:relaxed"] = ("check", "#10B981"),
        ["mood_sad:sad"] = ("flag", "#3B82F6"),
        ["mood_acoustic:acoustic"] = ("bookmark", "#0EA5E9"),
        ["voice_instrumental:instrumental"] = ("settings", "#EC4899"),
        ["voice_instrumental:voice"] = ("user", "#78716C"),
    };

    public async Task SeedAsync(CancellationToken ct = default)
    {
        var taxonomy = await LoadResourceAsync<TaggingTaxonomy>(TaxonomyResource, ct);
        var descriptions = (await LoadResourceAsync<TagDescriptions>(DescriptionsResource, ct)).Descriptions;

        var existingKeys = await dbContext.Tags
            .Where(t => t.ExternalKey != null)
            .Select(t => t.ExternalKey!)
            .ToHashSetAsync(ct);

        var parentsToCreate = CreateGenreParents(taxonomy, descriptions, existingKeys);
        dbContext.Tags.AddRange(parentsToCreate);
        await dbContext.SaveChangesAsync(ct);

        var parentTags = await dbContext.Tags
            .Where(t => t.Facet == TagFacet.Genre && t.ParentId == null)
            .ToDictionaryAsync(t => t.Name, t => t, ct);

        var childrenToCreate = CreateGenreChildren(taxonomy, parentTags, descriptions, existingKeys);
        dbContext.Tags.AddRange(childrenToCreate);
        await dbContext.SaveChangesAsync(ct);

        var moodsToCreate = CreateMoodTags(taxonomy, descriptions, existingKeys);
        dbContext.Tags.AddRange(moodsToCreate);
        await dbContext.SaveChangesAsync(ct);

        var descriptionsUpdated = await SyncDescriptionsAsync(descriptions, ct);
        var parentsUpdated = await SyncGenreParentsAsync(taxonomy, parentTags, ct);

        var created = parentsToCreate.Count + childrenToCreate.Count + moodsToCreate.Count;
        logger.LogInformation(
            "Tag taxonomy seed complete: {Created} created, {Existing} already present, {DescriptionsUpdated} descriptions updated, {ParentsUpdated} genres moved to another parent.",
            created, existingKeys.Count, descriptionsUpdated, parentsUpdated);
    }

    private async Task<int> SyncGenreParentsAsync(
        TaggingTaxonomy taxonomy,
        Dictionary<string, Tag> parentTags,
        CancellationToken ct)
    {
        var labels = taxonomy.GenreLabels.ToHashSet();
        var subgenres = await dbContext.Tags
            .Where(t => t.OwnerId == SystemConfig.SystemId && t.Facet == TagFacet.Genre && t.ParentId != null)
            .ToListAsync(ct);

        var now = DateTime.UtcNow;
        var updated = 0;
        foreach (var tag in subgenres)
        {
            if (tag.ExternalKey is null || !labels.Contains(tag.ExternalKey)) continue;

            var parent = FindParent(tag.ExternalKey, taxonomy, parentTags);
            if (tag.ParentId == parent.Id) continue;

            tag.ParentId = parent.Id;
            tag.Icon = parent.Icon;
            tag.Color = parent.Color;
            tag.UpdatedBy = SystemConfig.SystemId;
            // The workers correct tagged songs and genre playlists when they see a newer timestamp
            tag.UpdatedAt = now;
            updated++;
        }

        if (updated > 0)
        {
            await dbContext.SaveChangesAsync(ct);
        }

        return updated;
    }

    private async Task<int> SyncDescriptionsAsync(
        Dictionary<string, string> descriptions,
        CancellationToken ct)
    {
        var systemTags = await dbContext.Tags
            .Where(t => t.OwnerId == SystemConfig.SystemId && t.ExternalKey != null)
            .ToListAsync(ct);

        var updated = 0;
        foreach (var tag in systemTags)
        {
            if (!descriptions.TryGetValue(tag.ExternalKey!, out var description)) continue;
            if (tag.Description == description) continue;

            tag.Description = description;
            tag.UpdatedBy = SystemConfig.SystemId;
            updated++;
        }

        if (updated > 0)
        {
            await dbContext.SaveChangesAsync(ct);
        }

        return updated;
    }

    private static List<Tag> CreateGenreParents(
        TaggingTaxonomy taxonomy,
        Dictionary<string, string> descriptions,
        HashSet<string> existingKeys)
    {
        var tags = new List<Tag>();
        for (var i = 0; i < taxonomy.GenreParents.Count; i++)
        {
            var name = taxonomy.GenreParents[i];
            if (existingKeys.Contains(name)) continue;

            tags.Add(new Tag
            {
                Name = name,
                Icon = GenreParentIcons[i % GenreParentIcons.Length],
                Color = GenrePalette[i % GenrePalette.Length],
                Description = descriptions.GetValueOrDefault(name),
                ExternalKey = name,
                Facet = TagFacet.Genre,
                OwnerId = SystemConfig.SystemId,
                UpdatedBy = SystemConfig.SystemId,
            });
        }

        return tags;
    }

    private static List<Tag> CreateGenreChildren(
        TaggingTaxonomy taxonomy,
        Dictionary<string, Tag> parentTags,
        Dictionary<string, string> descriptions,
        HashSet<string> existingKeys)
    {
        var tags = new List<Tag>();
        foreach (var label in taxonomy.GenreLabels)
        {
            if (existingKeys.Contains(label)) continue;

            var childName = label.Split("---", 2)[1];
            var parent = FindParent(label, taxonomy, parentTags);

            tags.Add(new Tag
            {
                Name = childName,
                Icon = parent.Icon,
                Color = parent.Color,
                Description = descriptions.GetValueOrDefault(label),
                ExternalKey = label,
                Facet = TagFacet.Genre,
                ParentId = parent.Id,
                OwnerId = SystemConfig.SystemId,
                UpdatedBy = SystemConfig.SystemId,
            });
        }

        return tags;
    }

    // Discogs files some styles under a genre that misleads as a tag, such as Ethereal under Rock
    private static Tag FindParent(
        string label,
        TaggingTaxonomy taxonomy,
        Dictionary<string, Tag> parentTags)
    {
        var parentName = taxonomy.GenreParentCorrections.GetValueOrDefault(label)
                         ?? label.Split("---", 2)[0];

        if (!taxonomy.GenreParents.Contains(parentName))
        {
            throw new InvalidOperationException(
                $"Taxonomy label '{label}' references undeclared parent '{parentName}'.");
        }

        if (!parentTags.TryGetValue(parentName, out var parent))
        {
            throw new InvalidOperationException(
                $"Taxonomy label '{label}' has no seeded parent tag '{parentName}'.");
        }

        return parent;
    }

    private static List<Tag> CreateMoodTags(
        TaggingTaxonomy taxonomy,
        Dictionary<string, string> descriptions,
        HashSet<string> existingKeys)
    {
        var tags = new List<Tag>();
        foreach (var entry in taxonomy.MoodTags)
        {
            if (existingKeys.Contains(entry.ExternalKey)) continue;

            var presentation = MoodPresentation.TryGetValue(entry.ExternalKey, out var known)
                ? known
                : (Icon: "tag", Color: "#94A3B8");

            tags.Add(new Tag
            {
                Name = entry.Name,
                Icon = presentation.Icon,
                Color = presentation.Color,
                Description = descriptions.GetValueOrDefault(entry.ExternalKey),
                ExternalKey = entry.ExternalKey,
                Facet = TagFacet.Mood,
                OwnerId = SystemConfig.SystemId,
                UpdatedBy = SystemConfig.SystemId,
            });
        }

        return tags;
    }

    private static async Task<T> LoadResourceAsync<T>(string resourceName, CancellationToken ct)
    {
        await using var stream = typeof(TagSeeder).Assembly.GetManifestResourceStream(resourceName)
                                 ?? throw new InvalidOperationException(
                                     $"Embedded resource '{resourceName}' not found.");

        return await JsonSerializer.DeserializeAsync<T>(stream, JsonSerializerOptions, ct)
               ?? throw new InvalidOperationException($"Failed to deserialize embedded resource '{resourceName}'.");
    }

    private static readonly JsonSerializerOptions JsonSerializerOptions =
        new(JsonSerializerDefaults.Web);

    private sealed class TaggingTaxonomy
    {
        [JsonPropertyName("version")] public string Version { get; set; } = "";

        [JsonPropertyName("genreParents")] public List<string> GenreParents { get; set; } = [];

        [JsonPropertyName("genreParentCorrections")]
        public Dictionary<string, string> GenreParentCorrections { get; set; } = [];

        [JsonPropertyName("genreLabels")] public List<string> GenreLabels { get; set; } = [];

        [JsonPropertyName("moodTags")] public List<MoodTagEntry> MoodTags { get; set; } = [];
    }

    private sealed class TagDescriptions
    {
        [JsonPropertyName("descriptions")] public Dictionary<string, string> Descriptions { get; set; } = [];
    }

    private sealed class MoodTagEntry
    {
        [JsonPropertyName("externalKey")] public string ExternalKey { get; set; } = "";

        [JsonPropertyName("name")] public string Name { get; set; } = "";
    }
}