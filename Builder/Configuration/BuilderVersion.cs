using System.Reflection;

namespace Builder.Configuration;

// The installer's own release, saved with every installation so a later run can tell which
// installer last wrote the settings. The number comes from the repository's VERSION file at build
// time. Only scripts/release/builder.sh records a commit; other builds end in -dev.
public static class BuilderVersion
{
    private const string CommitKey = "AlexandriaSourceCommit";

    private static readonly Assembly Self = typeof(BuilderVersion).Assembly;

    // As shown and saved: 0.1.0 for a release, 0.1.0-test.<commit> for a test build, 0.1.0-dev otherwise.
    public static string Current { get; } =
        Self.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";

    // The release number alone, as the source's VERSION file states it.
    public static string Number { get; } = Current.Split('-', 2)[0];

    // The commit the release script built from, or null for any other build.
    public static string? SourceCommit { get; } = Self.GetCustomAttributes<AssemblyMetadataAttribute>()
        .FirstOrDefault(attribute => attribute.Key == CommitKey)?.Value;
}
