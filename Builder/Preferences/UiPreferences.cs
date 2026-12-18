using System.Text.Json.Serialization;
using Builder.UI.Theming;

namespace Builder.Preferences;

// Persisted installer preferences.
// Lowercase key on disk; the explicit name also pins source-gen binding,
// which in the pinned Spectre/STJ alpha is otherwise case-sensitive.
public sealed class UiPreferences
{
    [JsonPropertyName("theme")]
    public string Theme { get; set; } = string.Empty;

    [JsonPropertyName("checkForUpdates")]
    public bool CheckForUpdates { get; set; } = true;
}
