using Alexandria.Data.Models.Enumerators;
using Alexandria.Dto.Directories;
using Alexandria.Dto.Files;
using Alexandria.Dto.Links;
using Alexandria.Dto.Trash;
using Directory = Alexandria.Data.Models.Directory;
using File = Alexandria.Data.Models.File;

namespace Alexandria.Common.Repositories;

public interface IDirectoryRepository : IRepository<Directory>
{
    /// <summary>The owner's live folder as its summary, subtree size included, or null.</summary>
    Task<DirectorySummaryDto?> GetDirectorySummaryAsync(Guid id, Guid ownerId, CancellationToken ct = default);

    /// <summary>
    /// Link targets for the folders among <paramref name="directoryIds"/> that
    /// <paramref name="userId"/> owns. Trashed folders come back as trashed.
    /// </summary>
    Task<IReadOnlyList<LinkTargetDto>> GetLinkTargetsAsync(IReadOnlyCollection<Guid> directoryIds, Guid userId,
        CancellationToken ct = default);

    /// <summary>
    /// Subtree size of each folder, keyed by id. Trashed or missing folders report zero.
    /// </summary>
    Task<Dictionary<Guid, long>> GetTreeSizesAsync(IReadOnlyCollection<Guid> directoryIds,
        CancellationToken ct = default);

    /// <summary>
    /// Full live subtree under <paramref name="directoryId"/> (breadth-first, not
    /// including the root itself). Used by scoped sweeps (e.g. policy backfill) that
    /// inherit into children; prefer the recursive-CTE updates for writes.
    /// </summary>
    Task<IEnumerable<Directory>> GetAllSubDirectoriesAsync(Guid directoryId,
        CancellationToken ct = default);

    /// <summary>
    /// The live <paramref name="rootIds"/> and every live folder below them, each with its parent,
    /// in one recursive query. Unbounded.
    /// </summary>
    Task<IReadOnlyList<DirectoryTreeNode>> GetSubtreeAsync(IReadOnlyCollection<Guid> rootIds,
        CancellationToken ct = default);

    Task<PaginatedResult<DirectorySummaryDto>> GetRootDirectoriesAsync(
        Guid ownerId,
        int page = 1,
        int pageSize = 25,
        SortBy sortBy = SortBy.Name,
        SortDirection sortDirection = SortDirection.Asc,
        CancellationToken ct = default);

    Task<PaginatedResult<DirectorySummaryDto>> GetSubdirectoriesAsync(Guid parentDirectoryId, Guid userId,
        int currentPage = 1,
        int pageSize = 25,
        SortDirection sortDirection = SortDirection.Asc,
        SortBy sortBy = SortBy.Name,
        CancellationToken ct = default);

    Task<PaginatedResult<FileResult>> GetRootFilesAsync(
        Guid ownerId,
        int page = 1,
        int pageSize = 25,
        SortBy sortBy = SortBy.Name,
        SortDirection sortDirection = SortDirection.Asc,
        CancellationToken ct = default);

    Task<PaginatedResult<DirectorySummaryDto>> FindDirectoryAsync(Guid userId, DirectorySearchQuery query,
        CancellationToken ct = default);

    Task<List<PathPartDto>> GetDirectoryPathAsync(Guid directoryId, CancellationToken ct = default);

    Task<bool> SetDirectoryFavoriteAsync(Guid directoryId, Guid userId, bool isStarred,
        CancellationToken ct = default);

    /// <summary>
    /// Adds live folders to the owner's favorites or takes them out, leaving their modified dates
    /// alone.
    /// </summary>
    /// <returns>How many folders were found. Missing, trashed and other people's folders don't
    /// count.</returns>
    Task<int> SetFavoritesAsync(Guid[] directoryIds, Guid userId, bool isStarred, CancellationToken ct = default);

    /// <summary>
    /// Copies a live folder with its live subfolders and files into
    /// <paramref name="destinationId"/>, numbering its name when a live folder there already uses
    /// it. Runs inside the caller's transaction, which copies to the same place wait for.
    /// </summary>
    /// <returns>The new folder at the destination and the ids of the copied files.</returns>
    Task<CopiedDirectory> CopyDirectoryAsync(Guid directoryId, Guid? destinationId, Guid userId,
        CancellationToken ct = default);

    Task MoveDirectoriesAsync(Guid[] ids, Guid? destinationId, Guid userId, CancellationToken ct = default);

    /// <summary>
    /// Restores folders that are still within the retention window, with the subfolders deleted
    /// together with them. A subfolder deleted earlier on its own stays in the trash.
    /// </summary>
    /// <returns>How many of <paramref name="ids"/> came back, not counting what is inside them.</returns>
    Task<int> RestoreDirectoriesAsync(Guid[] ids, Guid userId, CancellationToken ct = default);

    Task<int> DeleteDirectoryTreeAsync(Guid directoryId, Guid userId, CancellationToken ct = default);

    /// <summary>
    /// The user's restorable files and folders, newest deletion first, or best match first in a search. See
    /// <see cref="TrashQuery.NameContains"/> for when items inside a deleted folder are listed.
    /// </summary>
    Task<PaginatedResult<TrashItemDto>> GetTrashAsync(Guid userId, TrashQuery query, CancellationToken ct = default);

    /// <summary>
    /// What was deleted together with a folder, one level deep, folders first.
    /// </summary>
    /// <returns><c>null</c> when the folder isn't in the user's trash or can't be restored anymore.</returns>
    Task<PaginatedResult<TrashItemDto>?> GetTrashContentsAsync(Guid directoryId, Guid userId, int page, int pageSize,
        CancellationToken ct = default);

    Task<List<BulkDownloadEntry>> GetBulkDownloadEntriesAsync(
        Guid[] directoryIds,
        Guid[] fileIds,
        Guid userId,
        CancellationToken ct = default);
}