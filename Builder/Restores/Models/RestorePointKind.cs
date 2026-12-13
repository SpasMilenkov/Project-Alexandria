namespace Builder.Restores.Models;

public enum RestorePointKind
{
    // Everything up to the newest change that reached the backups.
    Latest,

    // The database exactly as one backup saw it.
    Backup,

    // The database as it was at a chosen moment.
    Time,

    // A dump folder made with `--backup database`.
    Dump,
}
