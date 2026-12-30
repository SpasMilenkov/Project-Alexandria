using Alexandria.Data.Models;

namespace Alexandria.Repositories.Copying;

/// <summary>
/// Names for copied or restored items landing in a folder: the original name when it's free, otherwise
/// "Name (2)", "Name (3)" and so on, with a file's extension kept at the end.
/// </summary>
internal static class CopyNames
{
    private const int MaxLength = ValidationConstants.StringLengths.MediumString;

    // Leaves room for one character of the stem and a number up to " (9999)"
    private const int LongestExtension = MaxLength - 8;

    public static string FirstFree(string name, IReadOnlySet<string> takenNames, bool keepExtension)
    {
        if (!takenNames.Contains(name)) return name;

        var (stem, extension) = Split(name, keepExtension);

        for (var counter = 2;; counter++)
        {
            var suffix = $" ({counter})";

            // Long names give up the end of their stem so the suffix and extension still fit
            var room = MaxLength - suffix.Length - extension.Length;
            var candidate = (stem.Length > room ? stem[..room] : stem) + suffix + extension;

            if (!takenNames.Contains(candidate)) return candidate;
        }
    }

    private static (string Stem, string Extension) Split(string name, bool keepExtension)
    {
        if (!keepExtension) return (name, string.Empty);

        var extension = Path.GetExtension(name);

        // A dotfile such as ".env" is all extension; numbering its stem would give " (2).env"
        if (extension.Length == 0 || extension.Length == name.Length) return (name, string.Empty);

        // In a long name with a single early dot, what follows the dot is text, not an extension
        if (extension.Length > LongestExtension) return (name, string.Empty);

        return (name[..^extension.Length], extension);
    }
}