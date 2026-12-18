using Builder.Configuration;

namespace Builder.Updates.Models;

// Which Alexandria an installation runs, taken from what the Builder that set it up recorded. The
// source folder cannot tell, because it may have been moved to other code since.
public sealed record InstalledVersion
{
    // Early Builders recorded this number before there were releases.
    private static readonly Version Draft = new(0, 4, 0);

    public static readonly Version FirstRelease = new(0, 1, 0);

    // Safe in an image tag and a folder name.
    public required string Label { get; init; }

    // Null for an installation from before the first release.
    public Version? Number { get; init; }

    public string Display => Number is null ? "a version from before 0.1.0" : Label;

    public static InstalledVersion Of(InstallationConfig saved) => Of(saved.InstallerVersion, Parse(BuilderVersion.Number));

    internal static InstalledVersion Of(string recorded, Version? builder)
    {
        var number = NumberOf(recorded);

        if (number is null || (number == Draft && builder < Draft)) return new InstalledVersion { Label = "before-0.1.0" };

        return new InstalledVersion { Label = recorded, Number = number };
    }

    public bool IsOlderThan(Version version) => Number is null || Number < version;

    // Without the suffix of a test build.
    internal static Version? NumberOf(string label) => Parse(label.Split('-', 2)[0]);

    internal static Version? Parse(string value) => Version.TryParse(value, out var version) ? version : null;
}
