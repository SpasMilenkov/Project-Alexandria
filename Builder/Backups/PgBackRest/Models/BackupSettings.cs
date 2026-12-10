namespace Builder.Backups.PgBackRest.Models;

// Kept next to the backup container's configuration as alexandria.json. Nothing in it is secret.
public sealed record BackupSettings
{
    public required string Stanza { get; init; }
    public required bool LocalEncrypted { get; init; }
    public required bool S3 { get; init; }
    public required DateTimeOffset SetUpAt { get; init; }
}
