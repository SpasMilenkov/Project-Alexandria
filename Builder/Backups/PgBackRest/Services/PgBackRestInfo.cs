using System.Text.Json;
using Builder.Backups.PgBackRest.Models;

namespace Builder.Backups.PgBackRest.Services;

// Reads `pgbackrest info --output=json`.
internal static class PgBackRestInfo
{
    public const string MigrationAnnotation = "alexandria-migration";

    // Only backups of the Postgres version the stanza is at now, since older ones cannot be restored
    // into it. After an upgrade those stay until they expire.
    public static IReadOnlyList<RepositoryBackup> Backups(string json, string stanza)
    {
        using var document = Parse(json);
        var entry = document.RootElement.EnumerateArray().FirstOrDefault(item => item.GetProperty("name").GetString() == stanza);

        if (entry.ValueKind == JsonValueKind.Undefined || NewestVersion(entry) is not { } newest) return [];

        // Each repository numbers its versions on its own, so one set up later counts from 1 again.
        var current = entry.GetProperty("db").EnumerateArray()
            .Where(db => db.GetProperty("version").GetString() == newest)
            .Select(db => (db.GetProperty("id").GetInt32(), db.GetProperty("repo-key").GetInt32()))
            .ToHashSet();

        return entry.GetProperty("backup").EnumerateArray()
            .Where(backup => !backup.TryGetProperty("error", out var error) || !error.GetBoolean())
            .Where(backup => current.Contains((backup.GetProperty("database").GetProperty("id").GetInt32(),
                backup.GetProperty("database").GetProperty("repo-key").GetInt32())))
            .Select(Read)
            .OrderBy(backup => backup.FinishedAt)
            .ToArray();
    }

    // The Postgres major version of the newest backups, or null when there are none.
    public static int? PostgresMajor(string json, string stanza)
    {
        using var document = Parse(json);
        var entry = document.RootElement.EnumerateArray().FirstOrDefault(item => item.GetProperty("name").GetString() == stanza);

        if (entry.ValueKind == JsonValueKind.Undefined) return null;

        return int.TryParse(NewestVersion(entry), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var major)
            ? major
            : null;
    }

    // The newest change file one repository holds for the Postgres version the stanza is at now,
    // without its timeline, or null when it holds none.
    public static string? NewestChangeFile(string json, string stanza, BackupRepository repository)
    {
        const int nameLength = 24;
        const int timelineLength = 8;
        using var document = Parse(json);
        var entry = document.RootElement.EnumerateArray().FirstOrDefault(item => item.GetProperty("name").GetString() == stanza);

        if (entry.ValueKind == JsonValueKind.Undefined || NewestVersion(entry) is not { } newest) return null;

        if (!entry.TryGetProperty("archive", out var archives)) return null;

        var current = entry.GetProperty("db").EnumerateArray()
            .Where(db => db.GetProperty("version").GetString() == newest && db.GetProperty("repo-key").GetInt32() == (int)repository)
            .Select(db => db.GetProperty("id").GetInt32())
            .ToHashSet();

        return archives.EnumerateArray()
            .Where(archive => archive.GetProperty("database").GetProperty("repo-key").GetInt32() == (int)repository
                              && current.Contains(archive.GetProperty("database").GetProperty("id").GetInt32()))
            .Select(archive => archive.TryGetProperty("max", out var max) && max.ValueKind == JsonValueKind.String ? max.GetString() : null)
            .OfType<string>()
            .Where(name => name.Length == nameLength)
            .Select(name => name[timelineLength..])
            .Max(StringComparer.Ordinal);
    }

    private static string? NewestVersion(JsonElement entry) => entry.GetProperty("db").GetArrayLength() == 0
        ? null
        : entry.GetProperty("db").EnumerateArray().MaxBy(db => db.GetProperty("id").GetInt32()).GetProperty("version").GetString();

    // The stanzas one repository holds, for setting up a new machine from another one's backups.
    // Ones that cannot be read there, for example under another passphrase, are left out. The overall
    // status cannot decide it, because a new machine's empty folder makes it differ across repositories.
    public static IReadOnlyList<string> Stanzas(string json, BackupRepository repository)
    {
        using var document = Parse(json);

        return document.RootElement.EnumerateArray()
            .Where(item => item.TryGetProperty("repo", out var repositories) && repositories.EnumerateArray().Any(entry =>
                entry.GetProperty("key").GetInt32() == (int)repository && entry.GetProperty("status").GetProperty("code").GetInt32() == 0))
            .Select(item => item.GetProperty("name").GetString()!)
            .Order(StringComparer.Ordinal)
            .ToArray();
    }

    // True only when every repository says the stanza is missing. Anything else counts as holding it,
    // a repository that could not be read included, so undoing a failed setup never deletes what was there.
    public static bool IsNew(string json, string stanza)
    {
        const int missingStanzaPath = 1;
        using var document = Parse(json);
        var entry = document.RootElement.EnumerateArray().FirstOrDefault(item => item.GetProperty("name").GetString() == stanza);

        return entry.ValueKind != JsonValueKind.Undefined
            && entry.TryGetProperty("repo", out var repositories)
            && repositories.GetArrayLength() > 0
            && repositories.EnumerateArray().All(repository => repository.GetProperty("status").GetProperty("code").GetInt32() == missingStanzaPath);
    }

    private static RepositoryBackup Read(JsonElement backup)
    {
        var info = backup.GetProperty("info");
        var repository = info.GetProperty("repository");
        var timestamp = backup.GetProperty("timestamp");
        string? migration = null;

        if (backup.TryGetProperty("annotation", out var annotation) && annotation.TryGetProperty(MigrationAnnotation, out var value))
        {
            migration = value.GetString();
        }

        return new RepositoryBackup
        {
            Label = backup.GetProperty("label").GetString()!,
            Kind = backup.GetProperty("type").GetString() == "full" ? BackupKind.Full : BackupKind.Incremental,
            Repository = ReadRepository(backup.GetProperty("database").GetProperty("repo-key").GetInt32()),
            StartedAt = DateTimeOffset.FromUnixTimeSeconds(timestamp.GetProperty("start").GetInt64()),
            FinishedAt = DateTimeOffset.FromUnixTimeSeconds(timestamp.GetProperty("stop").GetInt64()),
            StoredBytes = repository.GetProperty("delta").GetInt64(),
            DatabaseBytes = info.GetProperty("size").GetInt64(),
            Migration = migration,
        };
    }

    // The Builder only ever sets up these two, so another number is not guessed at.
    private static BackupRepository ReadRepository(int key) => Enum.IsDefined((BackupRepository)key)
        ? (BackupRepository)key
        : throw new BackupException($"pgBackRest listed a backup in repository {key}, which the Builder did not set up.");

    private static JsonDocument Parse(string json)
    {
        try
        {
            return JsonDocument.Parse(json);
        }
        catch (JsonException error)
        {
            throw new BackupException("pgBackRest's list of backups could not be read: " + error.Message);
        }
    }
}
