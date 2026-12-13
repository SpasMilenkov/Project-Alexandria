using System.Text.Json;

namespace Builder.Backups.PgBackRest.Services;

// Where the database and the backup container keep what backups need, as `compose config` resolves it.
internal sealed record ComposeMounts
{
    private const string ConfigTarget = "/etc/pgbackrest";
    private const string RepositoryTarget = "/var/lib/pgbackrest";
    private const string DataTarget = "/var/lib/postgresql";

    public required string DataVolume { get; init; }
    public required string ClientVolume { get; init; }
    public required string ServerVolume { get; init; }
    public required string RepositorySource { get; init; }
    public required bool RepositoryIsFolder { get; init; }

    public const string NoBackupContainer = "This stack's Compose file has no backup container yet. Update Alexandria's source and try again.";

    // The full description contains passwords, so only volume names and the folder leave this method.
    // Null when the Compose file has no backup container.
    public static ComposeMounts? Read(string composeConfig)
    {
        using var document = JsonDocument.Parse(composeConfig);
        var root = document.RootElement;
        var services = root.GetProperty("services");

        if (!services.TryGetProperty("pgbackrest", out var backup)) return null;

        var database = services.GetProperty("postgres");
        var repository = Mount(backup, RepositoryTarget);
        var dataVolume = VolumeName(root, Mount(database, DataTarget));

        // A new Postgres version gets a new volume, and a backup container still on the old one
        // would back up data that no longer changes.
        if (VolumeName(root, Mount(backup, DataTarget)) != dataVolume)
        {
            throw new BackupException("The Compose file gives the backup container a different database volume than the database. " +
                                      "Update Alexandria's source and try again.");
        }

        return new ComposeMounts
        {
            DataVolume = dataVolume,
            ClientVolume = VolumeName(root, Mount(database, ConfigTarget)),
            ServerVolume = VolumeName(root, Mount(backup, ConfigTarget)),
            RepositorySource = repository.GetProperty("type").GetString() == "bind"
                ? repository.GetProperty("source").GetString()!
                : VolumeName(root, repository),
            RepositoryIsFolder = repository.GetProperty("type").GetString() == "bind",
        };
    }

    private static JsonElement Mount(JsonElement service, string target)
    {
        if (service.TryGetProperty("volumes", out var mounts))
        {
            foreach (var mount in mounts.EnumerateArray().Where(mount => mount.GetProperty("target").GetString() == target))
            {
                return mount;
            }
        }

        throw new BackupException($"The Compose file mounts nothing at {target}. Update Alexandria's source and try again.");
    }

    private static string VolumeName(JsonElement root, JsonElement mount)
    {
        if (mount.GetProperty("type").GetString() != "volume")
        {
            throw new BackupException($"The Compose file mounts a folder at {mount.GetProperty("target").GetString()}, where a volume belongs.");
        }

        return root.GetProperty("volumes").GetProperty(mount.GetProperty("source").GetString()!).GetProperty("name").GetString()!;
    }
}
