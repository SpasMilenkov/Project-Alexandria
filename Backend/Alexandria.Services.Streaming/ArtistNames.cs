using System.Text.RegularExpressions;

namespace Alexandria.Services.Streaming;

/// <summary>
/// Reads individual artists out of a file's artist tag. Playlists and listening stats both
/// use it, so the same tag always means the same artists. Names match when they are equal
/// after trimming and lowercasing; "The Beatles" and "Beatles" stay separate.
/// </summary>
internal static partial class ArtistNames
{
    // "&" and "/" are left out because they are part of names like "Simon & Garfunkel" and "AC/DC"
    private static readonly char[] ListSeparators = [',', '、', ';'];

    [GeneratedRegex(@"\s+(?:feat\.?|ft\.?|featuring)\s+", RegexOptions.IgnoreCase)]
    private static partial Regex FeaturedArtistSeparator();

    public static string? Key(string? name)
    {
        return string.IsNullOrWhiteSpace(name) ? null : name.Trim().ToLowerInvariant();
    }

    /// <summary>Every distinct artist in the tag, in the order they are credited.</summary>
    public static IReadOnlyList<string> Split(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return [];

        var names = new List<string>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        foreach (var segment in value.Split(
                     ListSeparators,
                     StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            foreach (var part in FeaturedArtistSeparator().Split(segment))
            {
                var name = part.Trim();
                var key = Key(name);

                if (key is not null && seen.Add(key))
                    names.Add(name);
            }
        }

        return names;
    }

    /// <summary>The first credited artist.</summary>
    public static string? Lead(string? value)
    {
        var names = Split(value);

        return names.Count > 0 ? names[0] : null;
    }
}
