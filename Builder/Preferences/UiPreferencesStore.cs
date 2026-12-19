using System.Text.Json;
using Builder.Configuration;
using Builder.UI.Theming;

namespace Builder.Preferences;

// Loads and saves the installer's preferences from the user-level config
// directory. Reading failures fall back to defaults silently (a broken
// preference must never block install); saving failures are reported to the
// caller so the user can be told their choice will not stick.
public static class UiPreferencesStore
{
    private const string FileName = "theme.json";

    public static string? Load()
    {
        return LoadFrom(PreferencesDirectory());
    }

    public static bool Save(string themeId)
    {
        return SaveTo(PreferencesDirectory(), themeId);
    }

    public static bool ChecksForUpdates() => ChecksForUpdatesIn(PreferencesDirectory());

    public static bool SaveChecksForUpdates(bool enabled) => SaveChecksForUpdatesTo(PreferencesDirectory(), enabled);

    internal static string? LoadFrom(string directory)
    {
        var theme = Read(directory)?.Theme;

        return string.IsNullOrWhiteSpace(theme) ? null : theme;
    }

    internal static bool SaveTo(string directory, string themeId) => Write(directory, preferences => preferences.Theme = themeId);

    internal static bool ChecksForUpdatesIn(string directory) => Read(directory)?.CheckForUpdates ?? true;

    internal static bool SaveChecksForUpdatesTo(string directory, bool enabled) =>
        Write(directory, preferences => preferences.CheckForUpdates = enabled);

    private static UiPreferences? Read(string directory)
    {
        try
        {
            var path = Path.Combine(directory, FileName);

            if (!File.Exists(path))
            {
                return null;
            }

            return JsonSerializer.Deserialize(
                File.ReadAllText(path),
                AlexandriaJsonContext.Default.UiPreferences);
        }
        catch
        {
            // Corrupt or unreadable preferences fall back to the defaults
            return null;
        }
    }

    // The other preferences share the file, so they are written back as they were
    private static bool Write(string directory, Action<UiPreferences> change)
    {
        try
        {
            Directory.CreateDirectory(directory);

            var preferences = Read(directory) ?? new UiPreferences();
            change(preferences);
            var json = JsonSerializer.Serialize(preferences, AlexandriaJsonContext.Default.UiPreferences);

            File.WriteAllText(Path.Combine(directory, FileName), json);

            return true;
        }
        catch
        {
            return false;
        }
    }

    private static string PreferencesDirectory()
    {
        var baseDir = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

        return Path.Combine(baseDir, "alexandria-installer");
    }
}
