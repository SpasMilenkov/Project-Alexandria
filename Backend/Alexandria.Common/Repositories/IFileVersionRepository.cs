using Alexandria.Data.Models;
using Alexandria.Dto.Files;

namespace Alexandria.Common.Repositories;

public interface IFileVersionRepository : IRepository<FileVersion>
{
    Task<int> DeleteFileVersionsAsync(Guid[] fileIds, Guid ownerId, CancellationToken ct = default);
    Task<int> SoftDeleteFileVersionsAsync(Guid[] fileIds, Guid ownerId, CancellationToken ct = default);
    Task<int> SoftDeleteFileVersionsAsync(Guid fileId, Guid ownerId, CancellationToken ct = default);
    Task<(DownloadMetadata Metadata, Guid FileId, int VersionNumber)?> GetDownloadMetadataAsync(Guid versionId,
        Guid userId, CancellationToken ct = default);

    Task<PaginatedResult<FileVersionDto>> GetVersionsForFileAsync(Guid fileId, Guid ownerId, int page = 1,
        int pageSize = 10,
        CancellationToken ct = default);

    Task<bool> IsPromotedAsync(Guid versionId, CancellationToken ct = default);
    Task<bool> IsEncryptedAsync(Guid versionId, CancellationToken ct = default);
    Task<FileVersionDto?> GetMostRecentAsync(Guid fileId, Guid userId, CancellationToken ct = default);

    /// <summary>
    /// Restores a deleted version and makes it the active one. Its file is left as it is, so a
    /// file in the trash still has to be restored.
    /// </summary>
    /// <returns>The file the version belongs to.</returns>
    /// <exception cref="Exceptions.FileVersions.FileVersionNotFoundException">
    /// Thrown when the version isn't deleted, isn't the user's or is past the retention window.
    /// </exception>
    Task<Guid> RestoreFileVersionAsync(Guid versionId, Guid userId, CancellationToken ct = default);

    Task RemoveAsync(Guid versionId, Guid ownerId, CancellationToken ct = default);
    Task<VersionDownloadInfo?> GetVersionDownloadInfoAsync(Guid versionId, Guid userId, CancellationToken ct = default);
}