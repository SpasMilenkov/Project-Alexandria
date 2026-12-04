namespace Alexandria.Services.Storage.Content;

/// <summary>
/// Counts a name up ("photo.jpg", "photo 2.jpg", "photo 3.jpg") until it is free in a folder.
/// </summary>
internal static class FileNameCounter
{
    /// <summary>
    /// The name and its extension. A name that is all extension (".env") or has none ("README")
    /// keeps the whole name as its stem, so the counter goes at the end.
    /// </summary>
    public static (string Stem, string Extension) Split(string fileName)
    {
        var extension = Path.GetExtension(fileName);

        if (extension.Length == 0 || extension.Length == fileName.Length)
            return (fileName, string.Empty);

        return (fileName[..^extension.Length], extension);
    }

    /// <summary>
    /// The first of "stem.ext", "stem 2.ext" and up that isn't taken. Names compare ignoring case,
    /// because files can be downloaded or exported to a case-insensitive file system.
    /// </summary>
    public static string FirstFree(string stem, string extension, IReadOnlySet<string> takenNames)
    {
        var candidate = stem + extension;

        for (var counter = 2; Contains(takenNames, candidate); counter++)
            candidate = $"{stem} {counter}{extension}";

        return candidate;
    }

    private static bool Contains(IReadOnlySet<string> takenNames, string candidate) =>
        takenNames.Any(name => string.Equals(name, candidate, StringComparison.OrdinalIgnoreCase));
}
