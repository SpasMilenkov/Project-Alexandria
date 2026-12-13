namespace Alexandria.Dto.Backups;

/// <summary>How the last full or incremental backup ended, as the Builder reported it.</summary>
public enum BackupRunOutcome
{
    Succeeded = 0,
    Failed = 1,

    /// <summary>The database or its backup container was not running.</summary>
    StackStopped = 2,

    /// <summary>Only the backup folder's copy failed; the S3 copy was saved.</summary>
    FolderFailed = 3,

    /// <summary>Only the S3 copy failed; the backup folder's copy was saved.</summary>
    BucketFailed = 4,
}
