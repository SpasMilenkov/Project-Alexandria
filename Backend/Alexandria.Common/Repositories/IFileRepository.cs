using Alexandria.Data.Models.Enumerators;
using Alexandria.Dto.Files;
using Alexandria.Dto.Files.Streaming;
using Alexandria.Dto.Files.Streaming.Playlist;
using Alexandria.Dto.Files.Streaming.Shuffle;
using Alexandria.Dto.Links;
using Alexandria.Dto.Moves;
using File = Alexandria.Data.Models.File;

namespace Alexandria.Common.Repositories;

public interface IFileRepository : IRepository<File>
{
    Task<File> CreateAsync(File file, CancellationToken ct = default);
    Task<string?> GetMimeTypeByVersionIdAsync(Guid versionId, CancellationToken ct = default);

    /// <summary>
    /// The content behind the file's current version, when <paramref name="ownerId"/> owns the
    /// file. Trashed files count, since they can still be searched.
    /// </summary>
    Task<Guid?> GetCurrentContentObjectIdAsync(Guid fileId, Guid ownerId, CancellationToken ct = default);

    /// <summary>
    /// Loads the owner's file and locks its row until the surrounding transaction ends, so two
    /// saves against the same parent version can't both pass the current-version check. Call it
    /// inside a transaction; trashed files are returned too, for the caller to reject.
    /// </summary>
    Task<File?> GetForUpdateAsync(Guid fileId, Guid ownerId, CancellationToken ct = default);

    /// <summary>
    /// Names of the owner's live files directly in the folder that start with
    /// <paramref name="prefix"/>, ignoring case. Trashed files don't hold their names.
    /// </summary>
    Task<HashSet<string>> GetNamesStartingWithAsync(Guid? directoryId, Guid ownerId, string prefix,
        CancellationToken ct = default);

    /// <summary>
    /// Names of the owner's live files directly in the folder, ignoring case, leaving out
    /// <paramref name="exceptFileId"/> when given. Trashed files don't hold their names.
    /// </summary>
    Task<HashSet<string>> GetLiveNamesInFolderAsync(Guid? directoryId, Guid ownerId, Guid? exceptFileId,
        CancellationToken ct = default);

    /// <summary>
    /// What the owner's live files hold, for files that are directly in one of
    /// <paramref name="directoryIds"/> (<c>null</c> is Home) and have one of <paramref name="names"/>.
    /// A file whose content couldn't be stored is left out, because sending it again repairs it. An
    /// encrypted one is always included, since only its owner can encrypt it again.
    /// </summary>
    Task<List<StoredFileContent>> GetStoredContentAsync(IReadOnlyCollection<Guid?> directoryIds,
        IReadOnlyCollection<string> names, Guid ownerId, CancellationToken ct = default);

    Task<File> UpdateAsync(File file, CancellationToken ct = default);

    /// <summary>
    /// Link targets for the files among <paramref name="fileIds"/> that <paramref name="userId"/>
    /// owns and that have a current version. Trashed files come back as trashed.
    /// </summary>
    Task<IReadOnlyList<LinkTargetDto>> GetLinkTargetsAsync(IReadOnlyCollection<Guid> fileIds, Guid userId,
        CancellationToken ct = default);

    Task<FileResult?> GetFileWithTagsAsync(Guid userId, Guid fileId, CancellationToken ct = default);
    Task<string?> VersionBelongsToUserAsync(Guid versionId, Guid userId, CancellationToken ct = default);

    Task<File?> GetFileEntityWithTagsAsync(
        Guid fileId,
        CancellationToken ct = default);

    Task<PaginatedResult<FileResult>> GetFilesByDirectoryIdAsync(
        Guid parentDirectoryId,
        Guid userId,
        int currentPage = 1,
        int pageSize = 25,
        SortDirection sortDirection = SortDirection.Asc,
        SortBy sortBy = SortBy.Name,
        CancellationToken ct = default);

    Task<(DownloadMetadata fileMetadata, byte[] fileHash)?> GetDownloadMetadataAsync(Guid fileId, Guid userId,
        CancellationToken ct = default);

    /// <summary>
    /// Unbounded fetch-once input for auto-playlist grouping: one row per live file
    /// owned by <paramref name="ownerId"/>, with descriptive metadata and every tag
    /// assignment projected (suppression/deleted filtering happens in the pure
    /// grouping helper, not here). No tracking, no pagination: the reconciler needs
    /// the whole owner scope, and the paginated UI search cap does not fit it.
    /// </summary>
    Task<IReadOnlyList<AutoPlaylistGroupingRow>> GetAutoPlaylistGroupingRowsAsync(
        Guid ownerId, CancellationToken ct = default);

    /// <summary>
    /// Moves live files into <paramref name="destinationId"/>, or to Home when it's <c>null</c>. A
    /// name that a live file there already uses is numbered. Runs inside the caller's transaction,
    /// after <see cref="ITransactionLocks.LockTreeAsync"/> and a check of the destination.
    /// </summary>
    /// <param name="fileIds">The files to move.</param>
    /// <param name="destinationId">The folder to move them into.</param>
    /// <param name="userId">Who owns the files.</param>
    /// <param name="names">Names to give some of the files, by id. The others keep theirs.</param>
    /// <param name="ct">Token for cooperative cancellation.</param>
    /// <returns>The files that got another name because theirs was taken.</returns>
    /// <exception cref="Exceptions.Files.FilesNotFoundException">One of the files is missing, in the
    /// trash, or not the user's. None is moved.</exception>
    Task<IReadOnlyList<RenamedItemDto>> MoveFilesAsync(Guid[] fileIds, Guid? destinationId, Guid userId,
        IReadOnlyDictionary<Guid, string>? names = null, CancellationToken ct = default);

    Task<int> MarkAsDeletedAsync(Guid[] fileIds, Guid userId, CancellationToken ct = default);

    /// <summary>
    /// Adds live files to the owner's favorites or takes them out, leaving their modified dates alone.
    /// </summary>
    /// <returns>How many files were found. Missing, trashed and other people's files don't count.</returns>
    Task<int> SetFavoritesAsync(Guid[] fileIds, Guid userId, bool isStarred, CancellationToken ct = default);

    Task<bool> IsPromotedAsync(Guid fileId, CancellationToken ct = default);

    /// <summary>True when the file's current version is encrypted; false for a missing file.</summary>
    Task<bool> IsCurrentVersionEncryptedAsync(Guid fileId, CancellationToken ct = default);

    Task<PaginatedResult<FileResult>>
        FindFilesAsync(FileSearchQuery query, Guid userId, CancellationToken ct = default);

    /// <summary>
    /// Copies live files into <paramref name="destinationId"/>, numbering a name that a live file
    /// there already uses. Runs inside the caller's transaction, which copies to the same place
    /// wait for.
    /// </summary>
    /// <exception cref="Exceptions.Files.FilesNotFoundException">A file is missing, in the trash, not
    /// the user's, or never finished uploading. None is copied.</exception>
    Task<CopiedFiles> CopyFilesAsync(
        Guid[] fileIds,
        Guid? destinationId,
        Guid userId,
        CancellationToken ct = default);

    Task<long> GetDeletedSizeAsync(Guid userId, CancellationToken ct = default);

    /// <summary>
    /// Live file bytes per owner (all versions of non-deleted files, mirroring
    /// GetSizeByTypeAsync). No tracking.
    /// </summary>
    Task<Dictionary<Guid, long>> GetLiveSizeByOwnerAsync(CancellationToken ct = default);

    /// <summary>Version bytes of deleted files, all owners. No tracking.</summary>
    Task<long> GetTotalTrashSizeAsync(CancellationToken ct = default);

    Task<Dictionary<string, long>> GetSizeByTypeAsync(Guid userId, CancellationToken ct = default);
    Task<int> GetFileCountPerUserAsync(Guid userId, bool deletedOnly, CancellationToken ct = default);
    Task<long> GetStorageUsagePerUserAsync(Guid userId, bool onlyDeleted, CancellationToken ct = default);

    /// <summary>Makes one of the file's versions the current one. A deleted version is refused.</summary>
    /// <exception cref="Exceptions.FileVersions.FileVersionNotFoundException">Missing, deleted or not
    /// owned.</exception>
    Task ChangeActiveVersionAsync(Guid versionId, Guid fileId, Guid userId, CancellationToken ct = default);
    Task<FileResult?> GetFileWithOwnershipByIdAsync(Guid fileId, Guid userId, CancellationToken ct = default);
    Task UpdateCurrentVersionAsync(Guid fileId, Guid versionId, CancellationToken ct = default);
    Task<Guid?> GetCurrentVersionIdAsync(Guid fileId, Guid userId, CancellationToken ct = default);

    Task<PaginatedResult<MediaFileDto>> GetFilesForStreamingAsync(Guid userId, int page, int pageSize,
        string? query = null, Guid? playlistId = null, bool isVideo = false,
        Guid? anchorFileId = null, Guid? anchorPlaylistItemId = null, CancellationToken ct = default);

    /// <summary>
    /// Single streamable file with its resolved transcode job and descriptive metadata,
    /// or null when the file is missing, foreign, or has no Ready transcode.
    /// Backs deep links to the track page.
    /// </summary>
    Task<MediaFileDto?> GetStreamingFileAsync(Guid userId, Guid fileId, CancellationToken ct = default);

    /// <summary>
    /// Track count and bytes of the whole music library: the audio files
    /// <see cref="GetFilesForStreamingAsync"/> lists, each at its current version's size.
    /// </summary>
    Task<MusicLibrarySize> GetMusicLibrarySizeAsync(Guid userId, CancellationToken ct = default);

    /// <summary>
    /// Unbounded lightweight shuffle candidates in canonical order, one per eligible
    /// occurrence before shuffle deduplication. No paging or Take.
    /// </summary>
    Task<IReadOnlyList<ShuffleCandidate>> GetShuffleCandidatesAsync(
        Guid userId, PlaybackSourceDto source, CancellationToken ct = default);

    /// <summary>
    /// Batch hydration for shuffle reads: media DTOs for only the supplied references.
    /// Missing or newly ineligible entries are omitted; order follows the supplied refs.
    /// </summary>
    Task<IReadOnlyList<MediaFileDto>> GetPlaybackEntriesAsync(
        Guid userId, PlaybackSourceDto source, IReadOnlyList<PlaybackSourceEntryRef> entryRefs,
        CancellationToken ct = default);
}