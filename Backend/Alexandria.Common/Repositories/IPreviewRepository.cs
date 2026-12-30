using Alexandria.Data.Models;
using Alexandria.Dto.Files;
using Alexandria.Dto.Previews;
using Alexandria.Dto.PreviewsStats;

namespace Alexandria.Common.Repositories;

public interface IPreviewRepository : IRepository<Preview>
{
    public Task<Preview> CreateAsync(Preview file, CancellationToken ct = default);
    public Task<Preview> UpdateAsync(Preview file, CancellationToken ct = default);

    /// <summary>Current all-time artifact count and size total per kind.</summary>
    Task<IReadOnlyList<PreviewKindTotals>> GetKindTotalsAsync(CancellationToken ct = default);

    /// <summary>
    /// Per-user preview storage over live files only: previews whose version and file are
    /// not deleted and whose file is owned by the user. No tracking.
    /// </summary>
    Task<(long TotalSize, int Count, IReadOnlyList<PreviewKindTotals> ByKind)> GetStorageByUserAsync(
        Guid userId, CancellationToken ct = default);

    /// <summary>
    /// Live preview bytes per file owner (same live-only rule as GetStorageByUserAsync).
    /// No tracking.
    /// </summary>
    Task<Dictionary<Guid, long>> GetSizeByOwnerAsync(CancellationToken ct = default);

    /// <summary>
    /// Single preview with its version and file for ownership checks. No tracking.
    /// </summary>
    Task<Preview?> GetWithFileAsync(Guid previewId, CancellationToken ct = default);

    /// <summary>
    /// Live previews of one file, optionally only those created before a cutoff
    /// (period cleanup). No tracking, version included for key fallback.
    /// </summary>
    Task<IReadOnlyList<Preview>> GetByFileAsync(
        Guid fileId, DateTime? createdBefore, CancellationToken ct = default);

    /// <summary>
    /// A user's preview artifacts over live files, optionally scoped to one file and/or
    /// created before a cutoff. Newest first with an id tiebreak for stable paging.
    /// </summary>
    Task<PaginatedResult<UserPreviewDto>> GetListByUserAsync(
        Guid userId, Guid? fileId, DateTime? createdBefore, int page, int pageSize,
        CancellationToken ct = default);

    /// <summary>
    /// Page of previews with no recorded size and an id after <paramref name="afterId"/>,
    /// ordered by id, for the startup backfill. Rows it cannot fill stay behind the cursor.
    /// No tracking, version included for object-key fallback.
    /// </summary>
    Task<IReadOnlyList<Preview>> GetMissingSizesAsync(
        Guid? afterId, int take, CancellationToken ct = default);

    /// <summary>
    /// The stored objects of every preview and cover that belongs to this content, leaving out any
    /// that a version with other content uses too. No tracking.
    /// </summary>
    Task<IReadOnlyList<string>> GetObjectKeysOfContentAsync(Guid contentObjectId, CancellationToken ct = default);

    /// <summary>
    /// Sets size only while none is recorded. Returns false when another writer won the race.
    /// </summary>
    Task<bool> TryBackfillSizeAsync(
        Guid previewId, long size, CancellationToken ct = default);
}