using System.Text.Json.Serialization;

namespace Builder.Updates.Models;

public sealed record ReleaseManifestFile
{
    [JsonPropertyName("file")]
    public string? File { get; init; }

    [JsonPropertyName("sha256")]
    public string? Sha256 { get; init; }
}
