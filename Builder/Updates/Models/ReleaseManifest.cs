using System.Text.Json.Serialization;

namespace Builder.Updates.Models;

// release-manifest.json as scripts/release/builder.sh writes it. Nothing in it is checked yet.
public sealed record ReleaseManifest
{
    [JsonPropertyName("version")]
    public string? Version { get; init; }

    [JsonPropertyName("commit")]
    public string? Commit { get; init; }

    // Missing in releases from before 0.2.0.
    [JsonPropertyName("notes")]
    public string? Notes { get; init; }

    [JsonPropertyName("builder")]
    public ReleaseManifestFile? Builder { get; init; }
}
