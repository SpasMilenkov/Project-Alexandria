using Alexandria.Data.Models.Enumerators;
using Alexandria.Dto.Directories;
using Alexandria.Dto.Files;
using Alexandria.Dto.Links;
using Alexandria.Dto.Moves;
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

    /// <summary>
    /// Moves live folders with everything in them into <paramref name="destinationId"/>, or to Home
    /// when it's <c>null</c>. A name that a live folder there already uses is numbered. A chosen
    /// folder inside another chosen one keeps its place in it. Runs inside the caller's transaction,
    /// after <see cref="ITransactionLocks.LockTreeAsync"/>.
    /// </summary>
    /// <param name="ids">The folders to move.</param>
    /// <param name="destinationId">The folder to move them into.</param>
    /// <param name="userId">Who owns the folders and the destination.</param>
    /// <param name="names">Names to give some of the folders, by id. The others keep theirs.</param>
    /// <param name="ct">Token for cooperative cancellation.</param>
    /// <exception cref="Exceptions.Directories.InvalidDirectoryDestinationException">The destination is
    /// missing, in the trash, or not the user's.</exception>
    /// <exception cref="Exceptions.Directories.DirectoriesNotFoundException">One of the folders is
    /// missing, in the trash, or not the user's. None is moved.</exception>
    /// <exception cref="Exceptions.Directories.DirectoryMoveException">The destination is one of the
    /// folders, or inside one.</exception>
    Task<MovedDirectories> MoveDirectoriesAsync(Guid[] ids, Guid? destinationId, Guid userId,
        IReadOnlyDictionary<Guid, string>? names = null, CancellationToken ct = default);

    /// <summary>
    /// Brings chosen items back from the trash. A folder returns with everything deleted together
    /// with it, while what was deleted earlier on its own stays. Deleted folders above an item come
    /// back too, without their other contents, so nothing live is left inside a deleted folder. A
    /// name that a live item has taken meanwhile is numbered. Runs inside the caller's transaction,
    /// which other restores of the same user wait for.
    /// </summary>
    /// <returns>
    /// The chosen items that came back. One that isn't in the user's trash, or is past the
    /// retention window, is left out.
    /// </returns>
    Task<IReadOnlyList<RestoredItemDto>> RestoreFromTrashAsync(TrashSelection selection, Guid userId,
        CancellationToken ct = default);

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