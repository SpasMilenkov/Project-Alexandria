using Builder.Updates.Models;

namespace Builder.Updates.Services;

// Reads the changelog that comes with the source.
internal static class ReleaseNotes
{
    public const string FileName = "CHANGELOG.md";

    private const string SectionStart = "## ";

    // The lines of every section newer than the installed version, newest first.
    public static IReadOnlyList<string> Since(string sourceFolder, InstalledVersion installed)
    {
        var path = Path.Combine(sourceFolder, FileName);

        return File.Exists(path) ? Since(File.ReadAllLines(path), installed) : [];
    }

    internal static IReadOnlyList<string> Since(IReadOnlyList<string> lines, InstalledVersion installed)
    {
        var notes = new List<string>();
        var wanted = false;

        foreach (var line in lines)
        {
            if (line.StartsWith(SectionStart, StringComparison.Ordinal))
            {
                // The date can follow the version.
                var version = line[SectionStart.Length..].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(string.Empty);
                wanted = InstalledVersion.Parse(version) is { } number && installed.IsOlderThan(number);
            }

            if (wanted) notes.Add(line);
        }

        return notes;
    }
}
