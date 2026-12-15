using Builder.Configuration;

namespace Builder.Workflow;

// A released Builder writes the Compose files from the templates it ships with, while the images
// are built from the source folder, so both have to be the same Alexandria version. A Builder run
// from a checkout has no commit recorded and uses whatever that checkout holds.
public static class SourceVersionCheck
{
    public const string VersionFile = "VERSION";

    private const int ShortCommit = 12;

    public static string? Validate(string sourceRoot) => Validate(sourceRoot, BuilderVersion.Number, BuilderVersion.SourceCommit);

    public static string? Validate(string sourceRoot, string version, string? commit)
    {
        if (commit is null) return null;

        var checkout = $"Check out the matching source with: git -C '{sourceRoot}' checkout v{version}";
        var path = Path.Combine(sourceRoot, VersionFile);
        string sourceVersion;

        try
        {
            if (!File.Exists(path))
            {
                return $"This Builder installs Alexandria {version}, but the source folder has no {VersionFile} file, " +
                       $"so it is older than the first release. {checkout}";
            }

            sourceVersion = File.ReadAllText(path).Trim();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return $"The source folder's {VersionFile} file could not be read: {error.Message}";
        }

        if (sourceVersion != version)
        {
            return $"This Builder installs Alexandria {version}, but the source folder holds {sourceVersion}. " +
                   $"{checkout}, or download the Builder released for {sourceVersion}.";
        }

        var revision = SourceRevisionReader.Read(sourceRoot);

        if (string.Equals(revision, commit, StringComparison.OrdinalIgnoreCase)) return null;

        if (revision == SourceRevisionReader.Unknown)
        {
            // A source download has no git metadata, so its VERSION file is all there is to compare.
            if (!Path.Exists(Path.Combine(sourceRoot, ".git"))) return null;

            // Git's reftable format keeps the commit in binary files the reader does not know.
            return $"The source folder's VERSION matches, but its git commit could not be read, so it may not be the " +
                   $"code this Builder was made for. If the repository uses git's reftable format, convert it with: " +
                   $"git -C '{sourceRoot}' refs migrate --ref-format=files. Otherwise clone v{version} again.";
        }

        return $"This Builder was built from commit {Short(commit)} of Alexandria {version}, but the source folder " +
               $"is at {Short(revision)}. {checkout}";
    }

    private static string Short(string commit) => commit.Length > ShortCommit ? commit[..ShortCommit] : commit;
}
