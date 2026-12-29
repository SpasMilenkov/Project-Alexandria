using Alexandria.Data.Models;
using Alexandria.Data.Models.Enumerators;
using Alexandria.Dto.Files;
using Alexandria.Dto.Metrics;

namespace Alexandria.Common.Services;

/// <summary>
/// Owns content bytes (<c>UploadBucket</c>, <c>TempBucket</c>, <c>StreamingBucket</c>):
/// upload lifecycle, downloads, presigned URLs, bulk zip, streaming output, manifest,
/// storage breakdown.
/// </summary>
public interface IContentStorageService
{
    // File Download
    Task<Stream> DownloadFile(Guid versionId, Guid userId, CancellationToken ct = default);
    Task<Stream> DownloadSeekableFile(Guid versionId, Guid userId, CancellationToken ct = default);
    Task<Stream> DownloadSeekableFile(Guid versionId, CancellationToken ct = default);

    /// <summary>
    /// Downloads the raw content object to a local file path, first waiting for it to be promoted,
    /// because jobs can reach a worker before promotion finishes.
    /// </summary>
    /// <param name="contentObjectId">The content object to download.</param>
    /// <param name="localFilePath">Absolute path of the file to write. The file is created or overwritten.</param>
    /// <param name="ct">Cancellation token.</param>
    Task DownloadContentObjectAsync(Guid contentObjectId, string localFilePath, CancellationToken ct = default);

    /// <summary>
    /// Uploads every file under <paramref name="localDirectory"/> (recursively) to the streaming
    /// bucket, preserving relative paths under <paramref name="keyPrefix"/>.
    /// Example: <c>{localDirectory}/hls/seg001.ts</c> → <c>{keyPrefix}/hls/seg001.ts</c>.
    /// </summary>
    /// <param name="localDirectory">Root of the local output tree to upload.</param>
    /// <param name="keyPrefix">Prefix applied to every key in the streaming bucket.</param>
    /// <param name="ct">Cancellation token.</param>
    Task UploadStreamingOutputAsync(string localDirectory, string keyPrefix, CancellationToken ct = default);

    /// <summary>
    /// Deletes all the old transpilation
    /// </summary>
    /// <param name="prefix"></param>
    /// <param name="ct"></param>
    /// <returns></returns>
    Task DeleteStreamingOutputByPrefixAsync(string prefix, CancellationToken ct = default);

    Task<string> GetStreamManifest(Guid versionId, Guid userId, CancellationToken ct = default);
    Task<DownloadInfo> GetFileDownloadDetails(Guid fileId, Guid userId, CancellationToken ct = default);
    Task<VersionDownload> GetFilVersioneDownloadDetails(Guid versionId, Guid userId, CancellationToken ct = default);

    Task StreamFile(
        Guid versionId,
        Stream destination,
        CancellationToken ct = default);

    FileCategory CategorizeFile(string mimeType);

    Task<string> GetFilePresignedUrl(Guid fileId, byte[] hash, string fileName, TimeSpan expiry);

    Task<UploadResult> FinalizeFileUpload(
        string objectName,
        Guid uploadId,
        Guid uploadedBy,
        byte[]? encryptionIv,
        byte[]? encryptionSalt,
        byte[]? integrityTag,
        string? encryptionHint,
        KeyDerivation? kdfVersion,
        int? iterationCount,
        int? kdfMemoryKiB,
        bool isEncrypted = false,
        Guid? directoryId = null,
        NameTakenAction ifNameTaken = NameTakenAction.NewVersion,
        CancellationToken ct = default
    );

    Task<(Guid, string)> InitiateFileUpload(
        string contentType,
        string clientHash,
        Guid userId,
        long contentLength,
        Guid? directoryId = null,
        CancellationToken ct = default
    );

    /// <summary>
    /// Creates upload rows and signed URLs for a batch. Results line up with
    /// <paramref name="items"/>, and an unusable destination only fails its own items. An item that
    /// gives a file name gets no upload when the folder already has that file with the same content,
    /// or has an encrypted file under that name.
    /// </summary>
    Task<IReadOnlyList<UploadInitResult>> InitiateFileUploads(
        IReadOnlyList<UploadInitItem> items,
        Guid userId,
        CancellationToken ct = default);

    /// <summary>
    /// Claims the upload, seals its bytes where no signed URL can write, and checks the
    /// sealed copy. Holds no database transaction, so it can run in parallel across scopes.
    /// A failure here abandons the upload.
    /// </summary>
    Task<VerifiedUpload> VerifyUploadAsync(
        Guid uploadId,
        Guid uploadedBy,
        Guid? directoryId,
        CancellationToken ct = default);

    /// <summary>
    /// Records a verified upload in one short transaction. A failure leaves the sealed bytes
    /// in place so the caller can retry in a fresh scope or call <see cref="AbandonUploadAsync"/>.
    /// </summary>
    /// <exception cref="Exceptions.Directories.DirectoryNotFoundException">The folder was deleted
    /// since the upload was verified.</exception>
    /// <exception cref="Exceptions.Files.EncryptedFileExistsException">The folder has an encrypted file
    /// with the name, and this upload isn't encrypted.</exception>
    Task<UploadResult> CommitUploadAsync(
        VerifiedUpload verified,
        UploadFinalizeItem item,
        CancellationToken ct = default);

    /// <summary>Ends a claimed upload as interrupted and removes its temp objects.</summary>
    Task AbandonUploadAsync(Guid uploadId, string tempObjectKey, CancellationToken ct = default);

    /// <summary>
    /// Reads a version's bytes for the editor. Not a download: nothing is audited and no signed
    /// URL is issued. Works before promotion has copied a fresh save to permanent storage.
    /// </summary>
    /// <exception cref="Exceptions.FileVersions.FileVersionNotFoundException">Missing, trashed or not owned.</exception>
    /// <exception cref="Exceptions.Files.FileContentNotEditableException">Encrypted or too large.</exception>
    Task<VersionText> ReadVersionTextAsync(Guid versionId, Guid userId, CancellationToken ct = default);

    /// <summary>
    /// Adds a version made from <paramref name="parentVersionId"/>, addressed by file id. The new
    /// version keeps the parent's MIME type. Text identical to the parent writes nothing. The
    /// file's draft is removed either way, provided it is at <paramref name="draftRevision"/>.
    /// </summary>
    /// <exception cref="Exceptions.FileVersions.FileVersionConflictException">
    /// The parent is no longer the file's current version.
    /// </exception>
    /// <exception cref="Exceptions.Files.FileDraftConflictException">
    /// The file has a draft at another revision than <paramref name="draftRevision"/>.
    /// </exception>
    /// <exception cref="Exceptions.Files.FileRecordNotFoundException">Missing, trashed or not owned.</exception>
    /// <exception cref="Exceptions.FileVersions.FileVersionNotFoundException">The parent isn't one of the file's versions.</exception>
    /// <exception cref="Exceptions.Files.FileContentNotEditableException">
    /// The parent is encrypted, not text, or too large to open; or the text is too large.
    /// </exception>
    Task<FileContentSaveResult> SaveTextContentAsync(
        Guid fileId,
        Guid parentVersionId,
        Guid? draftRevision,
        string text,
        Guid userId,
        CancellationToken ct = default);

    /// <summary>Creates a new file holding <paramref name="text"/>; never adds to an existing file.</summary>
    /// <exception cref="Exceptions.Files.FileNameTakenException">A live file in the folder has the name. Trashed files don't block it.</exception>
    Task<FileContentSaveResult> CreateTextFileAsync(
        string fileName,
        Guid? directoryId,
        string text,
        Guid userId,
        CancellationToken ct = default);

    Task<StorageBreakdown> GetStorageBreakdown(Guid userId, CancellationToken ct = default);

    Task<string> GetVersionPresignedUrl(Guid fileVersionId, Guid ownerId, CancellationToken ct = default);

    Task StreamBulkZipAsync(
        Guid[] directoryIds,
        Guid[] fileIds,
        Guid userId,
        Stream destination,
        CancellationToken ct = default);
}