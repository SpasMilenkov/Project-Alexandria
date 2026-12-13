using System.Globalization;
using System.Text;
using Builder.Backups.PgBackRest.Models;

namespace Builder.Backups.PgBackRest.Services;

// The two pgBackRest configurations: the backup container's, which holds every secret, and the
// database's, which only knows how to reach the backup container.
internal static class PgBackRestConfig
{
    public const string ServiceHost = "pgbackrest";
    public const string ClientName = "alexandria-database";
    public const string ConfigFolder = "/etc/pgbackrest";
    public const string ConfigFile = "pgbackrest.conf";
    public const string SettingsFile = "alexandria.json";
    public const string RepositoryRoot = "/var/lib/pgbackrest";
    public const string SocketFolder = "/var/run/postgresql";

    // Commands run in containers of their own beside the backup container, and a lock only keeps two
    // of them apart when all see the same folder. The socket volume is the local one they all mount
    // writable; the repository can be a network share, where locks are unreliable.
    public const string LockFolder = SocketFolder + "/pgbackrest";

    // Only acknowledgements live here, which pgBackRest rebuilds when they are lost, so the
    // container's own disk is enough.
    public const string SpoolFolder = "/tmp/pgbackrest";

    // Inside the bucket, so it can hold other things too.
    public const string BucketPath = "/alexandria-pgbackrest";

    public const int RetentionDays = 21;
    public const string QueueLimit = "1GiB";
    // A change file the timeout closes early is still written in full, so with small files an hour
    // costs a quiet database tens of megabytes a day instead of gigabytes. Self-hosted use accepts
    // losing up to that hour when the database's own disk dies.
    public const int ArchiveTimeoutSeconds = 3600;
    public const int ChangeFileMegabytes = 1;

    // pgBackRest retries a request to an unreachable bucket until this runs out, and while it does,
    // the folder waits for its copy of the same change file. Uploads that still move are not cut off.
    public const int BucketTimeoutSeconds = 15;

    // How long a backup waits for its last change file to reach its repository. While the bucket is
    // down, the folder only gets each file after an attempt at the bucket, which measured up to
    // 3 minutes and 20 seconds.
    public const int BackupWaitSeconds = 300;

    // Two workers send waiting change files, so one stuck on the bucket does not hold up the rest.
    private const string ArchiveWorkers = "2";

    private const string Cipher = "aes-256-cbc";

    public static string ArchiveCommand(string stanza) => $"pgbackrest --stanza={stanza} archive-push %p";

    public static string Server(string stanza, BackupSetupRequest request, string dataPath, string databaseUser)
    {
        var text = new StringBuilder("[global]\n");
        Line(text, "tls-server-address", "0.0.0.0");
        Line(text, "tls-server-cert-file", ConfigFolder + "/server.crt");
        Line(text, "tls-server-key-file", ConfigFolder + "/server.key");
        Line(text, "tls-server-ca-file", ConfigFolder + "/ca.crt");
        Line(text, "tls-server-auth", $"{ClientName}={stanza}");

        Repository(text, BackupRepository.Folder, request.EncryptLocal ? request.Passphrase : null);
        Line(text, "repo1-path", RepositoryRoot);

        if (request.S3 is { } s3)
        {
            var (host, port) = Endpoint(s3.Endpoint);

            Repository(text, BackupRepository.Bucket, request.Passphrase);
            Line(text, "repo2-type", "s3");
            Line(text, "repo2-path", BucketPath);
            Line(text, "repo2-s3-endpoint", host);

            if (port is not null) Line(text, "repo2-storage-port", port);

            Line(text, "repo2-s3-bucket", s3.Bucket);
            Line(text, "repo2-s3-region", s3.Region);
            Line(text, "repo2-s3-key", s3.AccessKey);
            Line(text, "repo2-s3-key-secret", s3.SecretKey);

            // Every S3-compatible provider understands it, unlike bucket names in the host.
            Line(text, "repo2-s3-uri-style", "path");

            if (!s3.VerifyTls) Line(text, "repo2-storage-verify-tls", "n");

            Line(text, "io-timeout", BucketTimeoutSeconds.ToString(CultureInfo.InvariantCulture));
        }

        Common(text);
        Line(text, "process-max", "2");
        Line(text, "start-fast", "y");
        Line(text, "archive-timeout", BackupWaitSeconds.ToString(CultureInfo.InvariantCulture));
        Line(text, "lock-path", LockFolder);
        Line(text, "log-level-console", "info");

        text.Append(CultureInfo.InvariantCulture, $"\n[{Stanza(stanza)}]\n");
        Line(text, "pg1-path", dataPath);
        Line(text, "pg1-socket-path", SocketFolder);
        Line(text, "pg1-user", databaseUser);

        return text.ToString();
    }

    public static string Client(string stanza, bool s3, string dataPath)
    {
        var text = new StringBuilder("[global]\n");
        RepositoryHost(text, BackupRepository.Folder);

        if (s3) RepositoryHost(text, BackupRepository.Bucket);

        Common(text);

        // A full queue drops the oldest changes instead of filling the database's disk.
        Line(text, "archive-push-queue-max", QueueLimit);

        // Postgres hands over one change file at a time and retries a failed one before any other.
        // Sending in the background gets the waiting ones into the folder while the bucket is down,
        // and Postgres's own retry already covers the bucket, so pgBackRest does not retry as well.
        Line(text, "archive-async", "y");
        Line(text, "spool-path", SpoolFolder);
        Line(text, "process-max", ArchiveWorkers);
        Line(text, "job-retry", "0");
        Line(text, "log-level-console", "warn");

        text.Append(CultureInfo.InvariantCulture, $"\n[{Stanza(stanza)}]\n");
        Line(text, "pg1-path", dataPath);

        return text.ToString();
    }

    private static void Repository(StringBuilder text, BackupRepository repository, string? passphrase)
    {
        var index = Number(repository);

        Line(text, $"repo{index}-retention-full-type", "time");
        Line(text, $"repo{index}-retention-full", RetentionDays.ToString(CultureInfo.InvariantCulture));
        Line(text, $"repo{index}-bundle", "y");
        Line(text, $"repo{index}-block", "y");

        if (passphrase is null) return;

        Line(text, $"repo{index}-cipher-type", Cipher);
        Line(text, $"repo{index}-cipher-pass", passphrase);
    }

    // The backup container keeps each repository's settings, so the database only needs the way there.
    private static void RepositoryHost(StringBuilder text, BackupRepository repository)
    {
        var index = Number(repository);

        Line(text, $"repo{index}-host", ServiceHost);
        Line(text, $"repo{index}-host-type", "tls");
        Line(text, $"repo{index}-host-cert-file", ConfigFolder + "/client.crt");
        Line(text, $"repo{index}-host-key-file", ConfigFolder + "/client.key");
        Line(text, $"repo{index}-host-ca-file", ConfigFolder + "/ca.crt");
    }

    // pgBackRest's number for a repository, as it appears in option names and in --repo.
    public static string Number(BackupRepository repository) => ((int)repository).ToString(CultureInfo.InvariantCulture);

    // Whichever side sends a file compresses it, so both need the same setting.
    private static void Common(StringBuilder text)
    {
        Line(text, "compress-type", "zst");
        Line(text, "log-level-file", "off");

        // Errors otherwise go to standard output among the progress lines.
        Line(text, "log-level-stderr", "error");
    }

    // Providers show the endpoint as a URL or as host:port, while pgBackRest takes the host and port
    // apart and only speaks HTTPS.
    public static (string Host, string? Port) Endpoint(string endpoint)
    {
        var value = endpoint.Trim().TrimEnd('/');

        if (value.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
        {
            throw new BackupException("pgBackRest only reaches S3 over HTTPS. Use the endpoint's https address.");
        }

        if (value.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) value = value["https://".Length..];

        var colon = value.LastIndexOf(':');

        if (colon > 0 && ushort.TryParse(value[(colon + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out var port) && port > 0)
        {
            return (value[..colon], port.ToString(CultureInfo.InvariantCulture));
        }

        return (value, null);
    }

    // The project name becomes the stanza; Compose already restricts it to these characters.
    public static string Stanza(string name)
    {
        if (name.Length == 0 || !name.All(character => char.IsAsciiLetterOrDigit(character) || character is '-' or '_'))
        {
            throw new BackupException($"\"{name}\" cannot name a backup set. Use letters, digits, dashes and underscores.");
        }

        return name;
    }

    // A line break in a value would start a setting of its own.
    private static void Line(StringBuilder text, string key, string value)
    {
        if (value.Length == 0 || value.Any(char.IsControl) || value != value.Trim())
        {
            throw new BackupException($"The value for {key} is empty, has spaces around it or contains a line break.");
        }

        text.Append(key).Append('=').Append(value).Append('\n');
    }
}
