namespace Alexandria.Common.Services;

public interface IFavoriteService
{
    /// <summary>
    /// Adds a mixed selection of files and folders to the user's favorites or takes it out. Nothing
    /// is saved unless every item was found.
    /// </summary>
    /// <exception cref="Exceptions.Files.FilesNotFoundException">A file is missing, trashed, or not
    /// the user's.</exception>
    /// <exception cref="Exceptions.Directories.DirectoriesNotFoundException">A folder is missing,
    /// trashed, or not the user's.</exception>
    Task SetFavoritesAsync(Guid[] fileIds, Guid[] directoryIds, Guid userId, bool isStarred,
        CancellationToken ct = default);
}
