using Alexandria.Common;
using Alexandria.Common.Audit;
using Alexandria.Common.Exceptions;
using Alexandria.Common.Exceptions.Files;
using Alexandria.Common.Exceptions.FileVersions;
using Alexandria.Common.Playlists;
using Alexandria.Common.Services;
using Alexandria.Data.Models.Enumerators;
using Alexandria.Dto.Audit;
using Alexandria.Dto.Files;
using Alexandria.Dto.Files.Streaming;
using Alexandria.Dto.Moves;
using Alexandria.Dto.Trash;
using Microsoft.Extensions.Logging;
using DirectoryNotFoundException = Alexandria.Common.Exceptions.Directories.DirectoryNotFoundException;
using File = Alexandria.Data.Models.File;

namespace Alexandria.Services.Storage;

public class FileService(
    IUnitOfWork unitOfWork,
    IDirectoryService dirService,
    IOutbox outbox,
    IAuditWriter auditWriter,
    IPolicyBackfillQueue backfillQueue,
    ILogger<FileService> logger) : IFileService
{
    public async Task FolderWithOwnershipExistsAsync(Guid? directoryId, Guid ownerId, CancellationToken ct = default)
    {
        if (directoryId is null) return;

        var exists = await dirService.DirectoryExistsWithOwnershipAsync((Guid)directoryId, ownerId, ct);
        if (!exists) throw new DirectoryNotFoundException((Guid)directoryId);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<RenamedItemDto>> MoveFilesAsync(Guid[] fileIds, Guid? destinationId, Guid userId,
        IReadOnlyDictionary<Guid, string>? names = null, CancellationToken ct = default)
    {
        await unitOfWork.BeginTransactionAsync(ct);

        try
        {
            // Taken before the destination is checked, so it can't be deleted while files move into it.
            await unitOfWork.Locks.LockTreeAsync(userId, ct);
            await FolderWithOwnershipExistsAsync(destinationId, userId, ct);

            // Read before the move: whether a file needs a sweep depends on the folder it leaves
            IReadOnlyList<File> moving = [];
            if (destinationId is not null)
                moving = (await unitOfWork.Files.FindAsync(
                        f => ((IEnumerable<Guid>)fileIds).Contains(f.Id) && f.OwnerId == userId && f.DeletedAt == null,
                        ct))
                    .ToList();

            var renamed = await unitOfWork.Files.MoveFilesAsync(fileIds, destinationId, userId, names, ct);

            // Each file already gets a FileMoved row from the trigger; the summary lets the
            // history collapse the whole move into one line.
            if (fileIds.Length > 1)
                await RecordBulkAsync(AuditEventCode.FilesMovedBulk, fileIds, destinationId, userId, ct);

            if (destinationId is { } destination)
                await EnqueueMovedInBackfillAsync(moving, destination, ct);

            await unitOfWork.CommitAsync(ct);

            return renamed;
        }
        catch
        {
            await unitOfWork.RollbackAsync(ct);
            throw;
        }
    }

    /// <summary>
    /// Moved files keep their ids, so whatever was already done for them stays and the sweep only
    /// adds what the destination's rules are missing. A file that was already under the same
    /// policy has nothing new to get, and the sweep covers the moved files alone, so other files
    /// in the destination are never touched by a move.
    /// </summary>
    private async Task EnqueueMovedInBackfillAsync(IReadOnlyList<File> moved, Guid destinationId,
        CancellationToken ct)
    {
        var policy = await unitOfWork.DirectoryPolicies.ResolveEffectivePolicyAsync(destinationId, ct);
        if (policy is null) return;

        var changedPolicy = new List<Guid>();

        foreach (var fromFolder in moved.GroupBy(f => f.DirectoryId))
        {
            if (await EffectivePolicyIdAsync(fromFolder.Key, ct) == policy.Id) continue;

            changedPolicy.AddRange(fromFolder.Select(f => f.Id));
        }

        if (changedPolicy.Count == 0) return;

        await backfillQueue.EnqueuePolicyAsync(policy, DateTimeOffset.UtcNow, limitToFileIds: changedPolicy, ct: ct);
    }

    /// <summary>
    /// Copies are new files, so unlike a move there's no "same policy" shortcut: each one gets the
    /// destination's sweep. They arrive with their source's tags, enrichment and finished
    /// transcode, so the sweep only adds what the rules ask for beyond that, such as a missing
    /// rung, and other files in the destination are never touched.
    /// </summary>
    private async Task EnqueueCopiedInBackfillAsync(IReadOnlyList<Guid> copies, Guid destinationId,
        CancellationToken ct)
    {
        if (copies.Count == 0) return;

        var policy = await unitOfWork.DirectoryPolicies.ResolveEffectivePolicyAsync(destinationId, ct);
        if (policy is null) return;

        await backfillQueue.EnqueuePolicyAsync(policy, DateTimeOffset.UtcNow, limitToFileIds: copies, ct: ct);
    }

    private async Task<Guid?> EffectivePolicyIdAsync(Guid? directoryId, CancellationToken ct)
    {
        if (directoryId is null) return null;

        var policy = await unitOfWork.DirectoryPolicies.ResolveEffectivePolicyAsync(directoryId.Value, ct);

        return policy?.Id;
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<RenamedItemDto>> CopyFilesAsync(Guid[] fileIds, Guid? destinationId, Guid userId,
        CancellationToken ct = default)
    {
        await unitOfWork.BeginTransactionAsync(ct);

        try
        {
            // Taken before the destination is checked, so it can't be deleted while files are copied into it.
            await unitOfWork.Locks.LockTreeSharedAsync(userId, ct);
            await FolderWithOwnershipExistsAsync(destinationId, userId, ct);

            var copied = await unitOfWork.Files.CopyFilesAsync(fileIds, destinationId, userId, ct);

            // The copies only show up as FileCreated rows, which do not say where they came from.
            await RecordBulkAsync(AuditEventCode.FilesCopied, fileIds, destinationId, userId, ct);

            if (destinationId is { } destination)
                await EnqueueCopiedInBackfillAsync(copied.Ids, destination, ct);

            await unitOfWork.CommitAsync(ct);

            return copied.Renamed;
        }
        catch
        {
            await unitOfWork.RollbackAsync(ct);
            throw;
        }
    }

    public async Task<string?> VersionBelongsToUserAsync(Guid versionId, Guid userId, CancellationToken ct = default) =>
        await unitOfWork.Files.VersionBelongsToUserAsync(versionId, userId, ct);

    public async Task DeleteFilesAsync(Guid[] fileIds, Guid userId, bool hardDelete = false,
        CancellationToken ct = default)
    {
        await unitOfWork.BeginTransactionAsync(ct);
        try
        {
            var filesDeleted = await unitOfWork.Files.MarkAsDeletedAsync(fileIds, userId, ct);

            var versionsDeleted = hardDelete
                ? await unitOfWork.FileVersions.DeleteFileVersionsAsync(fileIds, userId, ct)
                : await unitOfWork.FileVersions.SoftDeleteFileVersionsAsync(fileIds, userId, ct);

            if (filesDeleted == 0)
                throw new FilesNotFoundException(fileIds);

            if (fileIds.Length > 1)
            {
                auditWriter.Record(new AuditEntry
                {
                    EventCode = AuditEventCode.FilesDeletedBulk,
                    // Moving to trash is a delete to the person doing it, even though the row stays.
                    OperationType = OperationType.Delete,
                    EntityType = EntityType.File,
                    OwnerId = userId,
                    Metadata = new Dictionary<string, object?>
                    {
                        ["file_count"] = filesDeleted,
                        ["version_count"] = versionsDeleted,
                        ["hard_delete"] = hardDelete,
                        ["file_ids"] = fileIds,
                    },
                });
            }

            await unitOfWork.CommitAsync(ct);
        }
        catch
        {
            await unitOfWork.RollbackAsync(ct);
            throw;
        }
    }

    public async Task<File> UpdateFileMetadataAsync(
        Guid fileId,
        Guid updatedBy,
        string? newName = null,
        string? newTitle = null,
        string? newArtist = null,
        string? newAlbum = null,
        string? newYear = null,
        CancellationToken ct = default)
    {
        logger.LogInformation(
            "Updating file metadata: FileId={FileId}, NewName={NewName}, NewTitle={NewTitle}, NewArtist={NewArtist}, NewAlbum={NewAlbum}, NewYear={NewYear}, UpdatedBy={UpdatedBy}",
            fileId, newName, newTitle, newArtist, newAlbum, newYear, updatedBy);

        await unitOfWork.BeginTransactionAsync(ct);

        try
        {
            var fileEntity = await unitOfWork.Files.GetByIdAsync(fileId, ct);
            if (fileEntity == null)
            {
                logger.LogWarning("File not found for metadata update: FileId={FileId}", fileId);
                throw new FileRecordNotFoundException(fileId);
            }

            if (!string.IsNullOrEmpty(newName) && newName != fileEntity.Name)
            {
                await EnsureNameIsFreeAsync(fileEntity, newName, ct);

                logger.LogDebug("Updating file name: FileId={FileId}, OldName={OldName}, NewName={NewName}",
                    fileId, fileEntity.Name, newName);
                fileEntity.Name = newName;
            }

            if (!string.IsNullOrEmpty(newTitle) || !string.IsNullOrEmpty(newArtist)
                                                || !string.IsNullOrEmpty(newAlbum) || !string.IsNullOrEmpty(newYear))
            {
                var metadata = await unitOfWork.MediaMetadata.FirstOrDefaultAsync(
                    m => m.FileId == fileId, ct);

                var isNew = metadata is null;
                metadata ??= new Data.Models.MediaMetadata
                {
                    Id = Guid.NewGuid(),
                    FileId = fileId,
                };

                var changes = new Dictionary<string, object?>();
                AddChange(changes, "title", metadata.Title, newTitle);
                AddChange(changes, "artist", metadata.Artist, newArtist);
                AddChange(changes, "album", metadata.Album, newAlbum);
                AddChange(changes, "year", metadata.Year, newYear);

                // MediaMetadata is worker-derived and has no trigger, so user edits are recorded here.
                if (changes.Count > 0)
                {
                    auditWriter.Record(new AuditEntry
                    {
                        EventCode = AuditEventCode.MediaMetadataEdited,
                        OperationType = OperationType.Update,
                        EntityType = EntityType.File,
                        EntityId = fileId,
                        OwnerId = fileEntity.OwnerId,
                        EntityName = fileEntity.Name,
                        Metadata = new Dictionary<string, object?> { ["changes"] = changes },
                    });
                }

                if (!string.IsNullOrEmpty(newTitle))
                    metadata.Title = newTitle;
                if (!string.IsNullOrEmpty(newArtist))
                    metadata.Artist = newArtist;
                if (!string.IsNullOrEmpty(newAlbum))
                    metadata.Album = newAlbum;
                if (!string.IsNullOrEmpty(newYear))
                    metadata.Year = newYear;
                metadata.UpdatedBy = updatedBy;
                metadata.UpdatedAt = DateTime.UtcNow;

                if (isNew)
                {
                    logger.LogInformation(
                        "No media metadata for file, creating row: FileId={FileId}", fileId);
                    await unitOfWork.MediaMetadata.CreateAsync(metadata, ct);
                }
                else
                {
                    await unitOfWork.MediaMetadata.UpdateAsync(metadata, ct);
                }

                fileEntity.MediaMetadata = metadata;
            }

            fileEntity.UpdatedBy = updatedBy;

            var updatedFile = await unitOfWork.Files.UpdateAsync(fileEntity, ct);

            // Bulk fans out through this method per item, so one enqueue point
            // covers both single and bulk edits with per-item ownership. Owner
            // comes from the entity, not the caller: single edit allows admins.
            await outbox.EnqueueAsync(
                PlaylistSyncMessage.SyncRoutingKey, PlaylistSyncMessage.Encode(fileId, fileEntity.OwnerId), ct);
            await unitOfWork.CommitAsync(ct);

            logger.LogInformation(
                "File metadata updated successfully: FileId={FileId}",
                fileId);

            return updatedFile;
        }
        catch (Exception ex)
        {
            // A missing file or a taken name is an answer to the caller, not a fault.
            if (ex is not DomainException)
                logger.LogError(ex,
                    "File metadata update failed: FileId={FileId}",
                    fileId);

            await unitOfWork.RollbackAsync(ct);
            throw;
        }
    }

    private async Task EnsureNameIsFreeAsync(File file, string name, CancellationToken ct)
    {
        await unitOfWork.Locks.LockTreeAsync(file.OwnerId, ct);

        // Read again now that no move can change the folder anymore.
        var current = await unitOfWork.Files.GetForUpdateAsync(file.Id, file.OwnerId, ct);

        if (current is null || current.DeletedAt is not null)
            throw new FileRecordNotFoundException(file.Id);

        await unitOfWork.Locks.LockFileNamesAsync(current.DirectoryId, file.OwnerId, ct);

        var taken = await unitOfWork.Files.GetLiveNamesInFolderAsync(current.DirectoryId, file.OwnerId, file.Id, ct);

        if (taken.Contains(name)) throw new FileNameTakenException(name, current.DirectoryId);
    }

    public async Task<IReadOnlyList<FileMetadataUpdateResult>> BulkUpdateFileMetadataAsync(
        Guid[] fileIds,
        Guid updatedBy,
        string? newTitle = null,
        string? newArtist = null,
        string? newAlbum = null,
        string? newYear = null,
        CancellationToken ct = default)
    {
        var results = new List<FileMetadataUpdateResult>(fileIds.Length);

        foreach (var fileId in fileIds)
        {
            try
            {
                var file = await unitOfWork.Files.GetByIdAsync(fileId, ct);
                if (file is null)
                {
                    results.Add(new FileMetadataUpdateResult(fileId, false, "File not found."));
                    continue;
                }

                if (file.OwnerId != updatedBy)
                {
                    logger.LogWarning(
                        "Bulk metadata update forbidden: FileId={FileId}, UpdatedBy={UpdatedBy}",
                        fileId, updatedBy);
                    results.Add(new FileMetadataUpdateResult(fileId, false, "Forbidden."));
                    continue;
                }

                await UpdateFileMetadataAsync(
                    fileId, updatedBy, null, newTitle, newArtist, newAlbum, newYear, ct);
                results.Add(new FileMetadataUpdateResult(fileId, true, null));
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex,
                    "Bulk metadata update failed for file: FileId={FileId}",
                    fileId);
                results.Add(new FileMetadataUpdateResult(fileId, false, ex.Message));
            }
        }

        var updated = results.Count(r => r.Success);

        if (updated > 1)
        {
            auditWriter.Record(new AuditEntry
            {
                EventCode = AuditEventCode.MediaMetadataEditedBulk,
                OperationType = OperationType.Update,
                EntityType = EntityType.File,
                OwnerId = updatedBy,
                Metadata = new Dictionary<string, object?>
                {
                    ["file_count"] = updated,
                    ["failed_count"] = results.Count - updated,
                    ["fields"] = ChangedFieldNames(newTitle, newArtist, newAlbum, newYear),
                },
            });

            await unitOfWork.SaveChangesAsync(ct);
        }

        return results;
    }

    private async Task RecordBulkAsync(AuditEventCode code, Guid[] fileIds, Guid? destinationId, Guid userId,
        CancellationToken ct)
    {
        string? destinationName = null;

        if (destinationId.HasValue)
        {
            var destination = await unitOfWork.Directories.GetByIdAsync(destinationId.Value, ct);
            destinationName = destination?.Name;
        }

        auditWriter.Record(new AuditEntry
        {
            EventCode = code,
            OperationType = code == AuditEventCode.FilesCopied ? OperationType.Create : OperationType.Update,
            EntityType = EntityType.File,
            OwnerId = userId,
            ParentEntityId = destinationId,
            EntityName = destinationName,
            Metadata = new Dictionary<string, object?>
            {
                ["file_count"] = fileIds.Length,
                ["destination_id"] = destinationId,
                ["destination_name"] = destinationName,
                ["file_ids"] = fileIds,
            },
        });
    }

    private static void AddChange(Dictionary<string, object?> changes, string field, string? oldValue,
        string? newValue)
    {
        if (string.IsNullOrEmpty(newValue) || newValue == oldValue)
            return;

        changes[field] = new Dictionary<string, object?> { ["old"] = oldValue, ["new"] = newValue };
    }

    private static List<string> ChangedFieldNames(string? title, string? artist, string? album, string? year)
    {
        var fields = new List<string>();

        if (!string.IsNullOrEmpty(title)) fields.Add("title");
        if (!string.IsNullOrEmpty(artist)) fields.Add("artist");
        if (!string.IsNullOrEmpty(album)) fields.Add("album");
        if (!string.IsNullOrEmpty(year)) fields.Add("year");

        return fields;
    }

    public async Task<PaginatedResult<FileResult>> GetRootFilesAsync(Guid ownerId, int page = 1,
        int pageSize = 25,
        SortBy sortBy = SortBy.Name,
        SortDirection sortDirection = SortDirection.Asc,
        CancellationToken ct = default)
    {
        return await unitOfWork.Directories.GetRootFilesAsync(ownerId, page, pageSize, sortBy,
            sortDirection,
            ct);
    }

    public async Task<PaginatedResult<FileResult>> GetFilesByDirectoryIdAsync(Guid directoryId,
        Guid ownerId,
        int page = 1,
        int pageSize = 25,
        SortBy sortBy = SortBy.Name,
        SortDirection sortDirection = SortDirection.Asc,
        CancellationToken ct = default)
    {
        var directoryExists =
            await unitOfWork.Directories.ExistsAsync(d => d.Id == directoryId && d.OwnerId == ownerId, ct);

        if (!directoryExists) throw new DirectoryNotFoundException(directoryId);

        return await unitOfWork.Files.GetFilesByDirectoryIdAsync(directoryId,
            ownerId,
            page, pageSize,
            sortDirection,
            sortBy,
            ct
        );
    }

    public async Task<PaginatedResult<FileResult>> SearchFileAsync(FileSearchQuery query, Guid userId,
        CancellationToken ct = default)
    {
        return await unitOfWork.Files.FindFilesAsync(query, userId, ct);
    }

    /// <inheritdoc/>
    public async Task SetFileFavoriteAsync(Guid fileId, Guid userId, bool isStarred, CancellationToken ct = default)
    {
        var updated = await unitOfWork.Files.SetFavoritesAsync([fileId], userId, isStarred, ct);

        if (updated == 0) throw new FileRecordNotFoundException(fileId);
    }

    public async Task<int> GetFileCountPerUserAsync(Guid userId, bool deletedOnly, CancellationToken ct = default)
    {
        return await unitOfWork.Files.GetFileCountPerUserAsync(userId, deletedOnly, ct);
    }

    public async Task<long> GetFileSizePerUserAsync(Guid userId, bool deletedOnly, CancellationToken ct = default)
    {
        return await unitOfWork.Files.GetStorageUsagePerUserAsync(userId, deletedOnly, ct);
    }

    public async Task<PaginatedResult<FileVersionDto>> GetVersionsForFileAsync(Guid fileId, Guid userId, int page = 1,
        int pageSize = 10, CancellationToken ct = default)
    {
        return await unitOfWork.FileVersions.GetVersionsForFileAsync(fileId: fileId, ownerId: userId, page: page,
            pageSize: pageSize, ct);
    }

    public async Task<Guid?> GetCurrentVersionIdAsync(Guid fileId, Guid userId, CancellationToken ct = default)
    {
        return await unitOfWork.Files.GetCurrentVersionIdAsync(fileId, userId, ct);
    }

    public async Task ChangeActiveVersionAsync(Guid versionId, Guid fileId, Guid userId, CancellationToken ct = default)
    {
        // An open page can still offer a version that was deleted somewhere else. As the current
        // version of a live file it would lose its content to the cleanup.
        var isDeleted = await unitOfWork.FileVersions.ExistsAsync(
            v => v.Id == versionId && v.FileId == fileId && v.File.OwnerId == userId && v.DeletedAt != null, ct);

        if (isDeleted)
            await RestoreFileVersionAsync(versionId, userId, ct);
        else
            await unitOfWork.Files.ChangeActiveVersionAsync(versionId, fileId, userId, ct);
    }

    public async Task RemoveFileVersionAsync(Guid fileVersionId, Guid userId, CancellationToken ct = default)
    {
        await unitOfWork.BeginTransactionAsync(ct);
        try
        {
            var version =
                await unitOfWork.FileVersions.FirstOrDefaultAsync(
                    f => f.Id == fileVersionId && f.File.OwnerId == userId, ct) ??
                throw new FileVersionNotFoundException(fileVersionId);

            var fileId = version.FileId;
            var currentVersionId = version.File.CurrentVersionId;

            await unitOfWork.FileVersions.RemoveAsync(fileVersionId, userId, ct);

            var remainingCount = await unitOfWork.FileVersions
                .CountAsync(f => f.FileId == fileId && f.DeletedAt == null, ct);

            if (remainingCount == 0)
            {
                var file = await unitOfWork.Files.GetByIdAsync(fileId, ct) ??
                           throw new FileRecordNotFoundException(fileId);

                unitOfWork.Files.Remove(file);
                await unitOfWork.CommitAsync(ct);
                return;
            }

            if (currentVersionId == fileVersionId)
            {
                var mostRecent = await unitOfWork.FileVersions.GetMostRecentAsync(fileId, userId, ct) ??
                                 throw new InvalidOperationException("No active version available");

                await unitOfWork.Files.UpdateCurrentVersionAsync(fileId, mostRecent.Id, ct);
            }

            await unitOfWork.CommitAsync(ct);
        }
        catch
        {
            await unitOfWork.RollbackAsync(ct);
            throw;
        }
    }

    public async Task<FileResult> GetFileWithOwnershipByIdAsync(Guid fileId, Guid userId,
        CancellationToken ct = default)
    {
        return await unitOfWork.Files.GetFileWithOwnershipByIdAsync(fileId: fileId, userId: userId, ct) ??
               throw new FileRecordNotFoundException(fileId);
    }

    public async Task RestoreFileVersionAsync(Guid fileVersionId, Guid userId, CancellationToken ct = default)
    {
        await unitOfWork.BeginTransactionAsync(ct);
        try
        {
            // Before anything changes, because a folder delete takes this lock first as well and the
            // two would block each other.
            await unitOfWork.Locks.LockTreeAsync(userId, ct);

            var fileId = await unitOfWork.FileVersions.RestoreFileVersionAsync(fileVersionId, userId, ct);

            // Finds nothing to do unless the file itself is in the trash.
            await unitOfWork.Directories.RestoreFromTrashAsync(new TrashSelection { FileIds = [fileId] }, userId, ct);

            // Share links and transcodes refuse content that is still marked for the cleanup.
            await unitOfWork.ContentObjects.ClearOrphaned(DateTime.UtcNow, ct);
            await unitOfWork.CommitAsync(ct);
        }
        catch
        {
            await unitOfWork.RollbackAsync(ct);
            throw;
        }
    }

    public Task<bool> IsVideo(Guid versionId, Guid userId,
        CancellationToken ct = default) =>
        unitOfWork.ContentObjects.IsVideo(versionId, userId, ct);

    public async Task<PaginatedResult<MediaFileDto>> GetFilesForStreamingAsync(Guid userId, int page, int pageSize,
        string? query = null, Guid? playlistId = null, bool isVideo = false,
        Guid? anchorFileId = null, Guid? anchorPlaylistItemId = null, CancellationToken ct = default)
        => await unitOfWork.Files.GetFilesForStreamingAsync(userId, page, pageSize, query, playlistId, isVideo,
            anchorFileId, anchorPlaylistItemId, ct);

    public async Task<MediaFileDto?> GetStreamingFileAsync(Guid userId, Guid fileId,
        CancellationToken ct = default)
        => await unitOfWork.Files.GetStreamingFileAsync(userId, fileId, ct);

    public async Task<MusicLibrarySize> GetMusicLibrarySizeAsync(Guid userId, CancellationToken ct = default)
        => await unitOfWork.Files.GetMusicLibrarySizeAsync(userId, ct);
}