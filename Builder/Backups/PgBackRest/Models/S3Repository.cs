namespace Builder.Backups.PgBackRest.Models;

// A bucket at any S3-compatible provider. The keys only ever reach the backup container's configuration.
public sealed record S3Repository
{
    // Host name, with a port when it is not 443.
    public required string Endpoint { get; init; }
    public required string Bucket { get; init; }
    public required string Region { get; init; }
    public required string AccessKey { get; init; }
    public required string SecretKey { get; init; }

    // Off only for test servers whose certificate no authority signed.
    public bool VerifyTls { get; init; } = true;

    // The generated text would include the secret key.
    public override string ToString() => $"S3 bucket {Bucket} at {Endpoint}";
}
