using Builder.Configuration;
using Builder.Updates.Models;

namespace Builder.Updates.Services;

// An unpacked release: the Builder, its templates and the source it was made from.
public sealed record ReleaseFolder
{
    public const string SourceName = "Source";

    public const string ExecutableName = "Builder";

    private const string TemplatesName = "Templates";
    private const string PartialSuffix = ".partial";

    public required string Folder { get; init; }
    public required string Label { get; init; }
    public required Version Number { get; init; }
    public required string Commit { get; init; }

    public string Source => Path.Combine(Folder, SourceName);
    public string Executable => Path.Combine(Folder, ExecutableName);

    // Null for a Builder that runs from a checkout, whose user keeps the source and the backups in hand.
    // Known without the Source folder, so a release that lost it does not pass for a checkout.
    public static Version? CurrentNumber => BuilderVersion.SourceCommit is null ? null : InstalledVersion.Parse(BuilderVersion.Number);

    // Null for a Builder that runs from a checkout or came without its source, which cannot update.
    public static ReleaseFolder? Current()
    {
        var folder = Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);

        if (BuilderVersion.SourceCommit is not { } commit || CurrentNumber is not { } number) return null;

        var release = new ReleaseFolder { Folder = folder, Label = BuilderVersion.Current, Number = number, Commit = commit };

        return Directory.Exists(release.Source) ? release : null;
    }

    // Where the installation keeps it, so it needs neither the download nor the user's checkout.
    public ReleaseFolder CopyTo(string destination, CancellationToken cancellationToken)
    {
        var copy = this with { Folder = destination };

        if (destination == Folder) return copy;

        var partial = destination + PartialSuffix;
        UpdateFolder.Remove(partial);
        Directory.CreateDirectory(partial);
        File.Copy(Executable, Path.Combine(partial, Path.GetFileName(Executable)));
        CopyFolder(Path.Combine(Folder, TemplatesName), Path.Combine(partial, TemplatesName), cancellationToken);
        CopyFolder(Source, Path.Combine(partial, SourceName), cancellationToken);
        UpdateFolder.Remove(destination);
        Directory.Move(partial, destination);

        return copy;
    }

    // File.Copy keeps the permissions, which the scripts among them need.
    private static void CopyFolder(string from, string to, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(to);

        foreach (var folder in Directory.EnumerateDirectories(from, "*", SearchOption.AllDirectories))
        {
            Directory.CreateDirectory(Path.Combine(to, Path.GetRelativePath(from, folder)));
        }

        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();
            File.Copy(file, Path.Combine(to, Path.GetRelativePath(from, file)));
        }
    }
}
