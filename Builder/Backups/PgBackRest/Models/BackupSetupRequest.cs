namespace Builder.Backups.PgBackRest.Models;

// What the user chose for regular backups.
public sealed record BackupSetupRequest
{
    // The repository goes into a folder of its own inside this one.
    public required string Folder { get; init; }
    public required bool EncryptLocal { get; init; }
    public S3Repository? S3 { get; init; }

    // Encrypts every copy that is encrypted. Null only when none is.
    public string? Passphrase { get; init; }

    public bool NeedsPassphrase => EncryptLocal || S3 is not null;

    // The generated text would include the passphrase and the S3 keys.
    public override string ToString() => $"Backups in {Folder}" + (S3 is null ? string.Empty : $" and {S3}");
}
