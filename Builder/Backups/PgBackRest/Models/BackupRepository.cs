namespace Builder.Backups.PgBackRest.Models;

// Where a stack's backups are kept. The values are pgBackRest's own repository numbers, as in
// repo1-path, --repo=2 and "repo-key", so they must not change.
public enum BackupRepository
{
    Folder = 1,
    Bucket = 2,
}
