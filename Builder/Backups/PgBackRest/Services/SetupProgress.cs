namespace Builder.Backups.PgBackRest.Services;

// How far a setup got, which decides what going back has to undo.
internal sealed class SetupProgress
{
    // Changes when Compose recreates the database container.
    public required string Database { get; set; }
    public string? BackupContainer { get; set; }

    // Only a folder this setup chose is forgotten again, never one another stack of the env file uses.
    public bool AddedRepository { get; set; }
    public bool Configured { get; set; }
    public bool Archiving { get; set; }
    public bool CreatedStanza { get; set; }
}
