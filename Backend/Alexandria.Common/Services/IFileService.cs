using Alexandria.Data.Models.Enumerators;
using Alexandria.Dto.Files;
using Alexandria.Dto.Files.Streaming;
using Alexandria.Dto.Moves;
using File = Alexandria.Data.Models.File;


namespace Alexandria.Common.Services;

/// <summary>Per-item outcome of a bulk metadata update (partial success expected).</summary>
public sealed record FileMetadataUpdateResult(Guid FileId, bool Success, string? Error);

public interface IFileService
{
    Task FolderWithOwnershipExistsAsync(Guid? directoryId, Guid ownerId, CancellationToken ct = default);

    /// <summary>
    /// Moves files into a folder, or to Home when <paramref name="destinationId"/> is <c>null</c>. A
    /// name that is taken there is numbered.
    /// </summary>
    /// <param name="fileIds">The files to move.</param>
    /// <param name="destinationId">The folder to move them into.</param>
    /// <param name="userId">Who owns the files and the folder.</param>
    /// <param name="names">Names to give some of the files, by id, so undoing a move can give an old
    /// name back. The others keep theirs.</param>
    /// <param name="ct">Token for cooperative cancellation.</param>
    /// <returns>The files that got another name because theirs was taken.</returns>
    /// <exception cref="Exceptions.Directories.DirectoryNotFoundException">The folder is missing, in the
    /// trash, or not the user's.</exception>
    /// <exception cref="Exceptions.Files.FilesNotFoundException">One of the files is missing, in the
    /// trash, or not the user's. None is moved.</exception>
    Task<IReadOnlyList<RenamedItemDto>> MoveFilesAsync(Guid[] fileIds, Guid? destinationId, Guid userId,
        IReadOnlyDictionary<Guid, string>? names = null, CancellationToken ct = default);

    /// <summary>
    /// Copies files into a folder, or to Home when <paramref name="destinationId"/> is <c>null</c>. A
    /// name that is taken there is numbered.
    /// </summary>
    /// <returns>The copies that got another name because their original's was taken.</returns>
    /// <exception cref="Exceptions.Directories.DirectoryNotFoundException">The folder is missing, in the
    /// trash, or not the user's.</exception>
    /// <exception cref="Exceptions.Files.FilesNotFoundException">One of the files is missing, in the
    /// trash, not the user's, or never finished uploading. None is copied.</exception>
    Task<IReadOnlyList<RenamedItemDto>> CopyFilesAsync(Guid[] fileIds, Guid? destinationId, Guid userId,
        CancellationToken ct = default);

    /// <summary>Adds a file to the user's favorites or takes it out.</summary>
    /// <exception cref="Exceptions.Files.FileRecordNotFoundException">The file is missing, trashed,
    /// or not the user's.</exception>
    Task SetFileFavoriteAsync(Guid fileId, Guid userId, bool isStarred, CancellationToken ct = default);

    Task<string?> VersionBelongsToUserAsync(Guid versionId, Guid userId, CancellationToken ct = default);

    Task<FileResult> GetFileWithOwnershipByIdAsync(Guid fileId, Guid userId, CancellationToken ct = default);
    Task DeleteFilesAsync(Guid[] fileIds, Guid userId, bool hardDelete = false, CancellationToken ct = default);

    /// <summary>Renames a file or edits its media details. Null values stay as they are.</summary>
    /// <exception cref="Exceptions.Files.FileRecordNotFoundException">The file is missing or
    /// trashed.</exception>
    /// <exception cref="Exceptions.Files.FileNameTakenException">Another live file in the folder has the
    /// new name, in any letter case.</exception>
    Task<File> UpdateFileMetadataAsync(
        Guid fileId,
        Guid updatedBy,
        string? newName = null,
        string? newTitle = null,
        string? newArtist = null,
        string? newAlbum = null,
        string? newYear = null,
        CancellationToken ct = default);

    /// <summary>
    /// Applies the same partial metadata update to each file independently (per-item commit).
    /// Ownership is enforced per item; failures are reported per item rather than aborting
    /// the batch. Bulk edits are owner-scoped only (no admin override, unlike single edit).
    /// </summary>
    Task<IReadOnlyList<FileMetadataUpdateResult>> BulkUpdateFileMetadataAsync(
        Guid[] fileIds,
        Guid updatedBy,
        string? newTitle = null,
        string? newArtist = null,
        string? newAlbum = null,
        string? newYear = null,
        CancellationToken ct = default);

    Task<PaginatedResult<FileResult>> GetRootFilesAsync(
        Guid ownerId,
        int page = 1,
        int pageSize = 25,
        SortBy sortBy = SortBy.Name,
        SortDirection sortDirection = SortDirection.Asc,
        CancellationToken ct = default);

    Task<PaginatedResult<FileResult>> GetFilesByDirectoryIdAsync(
        Guid directoryId,
        Guid ownerId,
        int page = 1,
        int pageSize = 25,
        SortBy sortBy = SortBy.Name,
        SortDirection sortDirection = SortDirection.Asc,
        CancellationToken ct = default);

    Task<PaginatedResult<FileResult>> SearchFileAsync(FileSearchQuery query, Guid userId,
        CancellationToken ct = default);

    Task<int> GetFileCountPerUserAsync(Guid userId, bool deletedOnly, CancellationToken ct = default);
    Task<long> GetFileSizePerUserAsync(Guid userId, bool deletedOnly, CancellationToken ct = default);

    Task<PaginatedResult<FileVersionDto>> GetVersionsForFileAsync(Guid fileId, Guid userId, int page = 1,
        int pageSize = 10,
        CancellationToken ct = default);

    Task<Guid?> GetCurrentVersionIdAsync(Guid fileId, Guid userId, CancellationToken ct = default);

    /// <summary>
    /// Makes one of the file's versions the current one. A deleted version is restored first, while
    /// it still can be, together with its file when that is in the trash.
    /// </summary>
    /// <exception cref="Exceptions.FileVersions.FileVersionNotFoundException">Missing, not owned, or
    /// deleted too long ago.</exception>
    Task ChangeActiveVersionAsync(Guid versionId, Guid fileId, Guid userId, CancellationToken ct = default);
    Task RemoveFileVersionAsync(Guid fileVersionId, Guid userId, CancellationToken ct = default);
    Task RestoreFileVersionAsync(Guid fileVersionId, Guid userId, CancellationToken ct = default);

    Task<bool> IsVideo(
        Guid versionId,
        Guid userId,
        CancellationToken ct = default);

    Task<PaginatedResult<MediaFileDto>> GetFilesForStreamingAsync(Guid userId, int page, int pageSize,
        string? query = null, Guid? playlistId = null, bool isVideo = false,
        Guid? anchorFileId = null, Guid? anchorPlaylistItemId = null, CancellationToken ct = default);

    Task<MediaFileDto?> GetStreamingFileAsync(Guid userId, Guid fileId, CancellationToken ct = default);

    Task<MusicLibrarySize> GetMusicLibrarySizeAsync(Guid userId, CancellationToken ct = default);
}