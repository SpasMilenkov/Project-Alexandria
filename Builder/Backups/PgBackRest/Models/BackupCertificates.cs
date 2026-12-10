namespace Builder.Backups.PgBackRest.Models;

// PEM text for the TLS link between the database and the backup container. The CA's key is not
// kept, so nothing can sign another certificate the backup container would accept.
public sealed record BackupCertificates
{
    public required string Authority { get; init; }
    public required string ServerCertificate { get; init; }
    public required string ServerKey { get; init; }
    public required string ClientCertificate { get; init; }
    public required string ClientKey { get; init; }

    // The generated text would include both private keys.
    public override string ToString() => "Backup certificates";
}
