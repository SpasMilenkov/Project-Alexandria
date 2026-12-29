namespace Alexandria.Services.Storage.Cleanup;

internal enum OrphanedDeleteResult
{
    /// <summary>A live version uses the content again, so nothing was removed.</summary>
    Skipped,
    Deleted,
    /// <summary>The rows are gone, but storage failed before all files were.</summary>
    FilesLeftBehind,
}
