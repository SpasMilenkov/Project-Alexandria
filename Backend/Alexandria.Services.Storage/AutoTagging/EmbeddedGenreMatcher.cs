using System.Globalization;
using System.Text;
using Alexandria.Data.Models;

namespace Alexandria.Services.Storage.AutoTagging;

/// <summary>
/// Matches the free-text genre stored in an audio file to the seeded genre tags. Case, accents
/// and punctuation are ignored. A name that fits several subgenres matches nothing unless an
/// alias settles it, because a missing tag is better than a wrong one.
/// </summary>
public sealed class EmbeddedGenreMatcher
{
    // No genre name contains these, so they always separate a list
    private static readonly char[] ListSeparators = [';', '|'];

    // These also appear inside names such as "Funk / Soul" and "Folk, World, & Country"
    private static readonly char[] NameSeparators = ['/', ','];

    private readonly Dictionary<string, Tag> _tagsByName = [];
    private readonly HashSet<string> _namesWithSeparator;

    public EmbeddedGenreMatcher(
        IReadOnlyCollection<Tag> genreTags,
        IReadOnlyCollection<KeyValuePair<string, string?>> aliases)
    {
        foreach (var sameName in genreTags.GroupBy(tag => Normalize(tag.Name)))
        {
            var tags = sameName.ToList();
            var tag = tags.Find(t => t.ParentId is null);

            if (tag is null && tags.Count == 1)
                tag = tags[0];

            if (tag is not null)
                _tagsByName[sameName.Key] = tag;
        }

        var tagsByKey = genreTags
            .Where(tag => tag.ExternalKey is not null)
            .ToDictionary(tag => tag.ExternalKey!);

        foreach (var (name, externalKey) in aliases)
        {
            var normalized = Normalize(name);

            if (externalKey is null)
                _tagsByName.Remove(normalized);
            else if (tagsByKey.TryGetValue(externalKey, out var tag))
                _tagsByName[normalized] = tag;
        }

        _namesWithSeparator = genreTags.Select(tag => tag.Name)
            .Concat(aliases.Select(alias => alias.Key))
            .Where(HasNameSeparator)
            .Select(Normalize)
            .ToHashSet();
    }

    /// <summary>
    /// The tags for <paramref name="genre"/>, with the parent of every matched subgenre.
    /// </summary>
    public IReadOnlyCollection<Guid> Match(string? genre)
    {
        var matches = new HashSet<Guid>();

        if (string.IsNullOrWhiteSpace(genre)) return matches;

        foreach (var part in genre.Split(ListSeparators))
            Collect(part, 0, matches);

        return matches;
    }

    private void Collect(string text, int separatorIndex, HashSet<Guid> matches)
    {
        if (Find(text) is { } tag)
        {
            matches.Add(tag.Id);

            if (tag.ParentId is { } parentId)
                matches.Add(parentId);

            return;
        }

        if (separatorIndex == NameSeparators.Length) return;

        foreach (var part in text.Split(NameSeparators[separatorIndex]))
            Collect(part, separatorIndex + 1, matches);
    }

    // Normalizing drops separators, so "Jazz/Rock" would read as Jazz-Rock. Text with a separator
    // is therefore only one genre when that genre's name is written with one too.
    private Tag? Find(string text)
    {
        var normalized = Normalize(text);

        if (HasNameSeparator(text) && !_namesWithSeparator.Contains(normalized)) return null;

        return _tagsByName.GetValueOrDefault(normalized);
    }

    private static bool HasNameSeparator(string text) => text.IndexOfAny(NameSeparators) >= 0;

    private static string Normalize(string value)
    {
        var normalized = new StringBuilder(value.Length);

        // Decomposing splits an accented letter into the letter and a mark, and the mark is dropped
        foreach (var character in value.Replace("&", "and").Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark) continue;

            if (char.IsLetterOrDigit(character))
                normalized.Append(char.ToLowerInvariant(character));
        }

        return normalized.ToString();
    }
}
