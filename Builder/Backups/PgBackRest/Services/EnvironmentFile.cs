using Builder.Common;

namespace Builder.Backups.PgBackRest.Services;

// Reads, sets and removes one variable in a Compose env file, leaving every other line as it was.
internal static class EnvironmentFile
{
    public static string? Read(string path, string name)
    {
        if (!File.Exists(path)) return null;

        var line = File.ReadLines(path).LastOrDefault(line => line.TrimStart().StartsWith(name + "=", StringComparison.Ordinal));

        return line is null ? null : Unquote(line.TrimStart()[(name.Length + 1)..].Trim());
    }

    // Single quotes, because Compose reads everything between them literally.
    public static void Set(string path, string name, string value)
    {
        if (value.Contains('\'') || value.Any(char.IsControl))
        {
            throw new BackupException("The folder's path cannot contain a single quote or a line break.");
        }

        var lines = File.Exists(path) ? File.ReadAllLines(path).ToList() : [];
        var entry = $"{name}='{value}'";
        var index = lines.FindLastIndex(line => line.TrimStart().StartsWith(name + "=", StringComparison.Ordinal));

        if (index >= 0)
        {
            lines[index] = entry;
        }
        else
        {
            lines.Add(entry);
        }

        Write(path, lines);
    }

    public static void Remove(string path, string name)
    {
        if (!File.Exists(path)) return;

        var lines = File.ReadAllLines(path);
        var kept = lines.Where(line => !line.TrimStart().StartsWith(name + "=", StringComparison.Ordinal)).ToList();

        if (kept.Count < lines.Length) Write(path, kept);
    }

    // Written beside it and moved over it, so an interruption never leaves half a file. The copy is
    // readable by its owner only from the start, since the file holds the stack's passwords.
    private static void Write(string path, List<string> lines)
    {
        UnixFileMode? mode = !OperatingSystem.IsWindows() && File.Exists(path) ? File.GetUnixFileMode(path) : null;

        ProtectedFile.WriteAtomic(path, string.Concat(lines.Select(line => line + Environment.NewLine)), mode);
    }

    private static string Unquote(string value)
    {
        if (value.Length >= 2 && value[0] == value[^1] && value[0] is '\'' or '"') return value[1..^1];

        return value;
    }
}
