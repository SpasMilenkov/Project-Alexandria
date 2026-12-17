using Alexandria.Data.Models;
using Alexandria.Data.Models.Enumerators;
using Alexandria.Dto.Enrichment;

namespace Alexandria.Common.Repositories;

public interface IEssentiaBatchRepository : IRepository<EssentiaBatch>
{
    /// <summary>
    /// Returns the batch with the given identifier, eagerly loading its batch-files.
    /// </summary>
    Task<EssentiaBatch?> GetWithFilesAsync(Guid batchId, CancellationToken ct = default);

    /// <summary>
    /// Returns all dispatched batches that were dispatched before the given cutoff.
    /// </summary>
    Task<IEnumerable<EssentiaBatch>> GetDispatchedSinceAsync(DateTime cutoff, CancellationToken ct = default);

    /// <summary>
    /// Returns the batches dispatched before the given cutoff whose backbone has not completed
    /// any batch since then (candidates for the timeout sweep). While batches keep completing,
    /// the older ones are only waiting for their turn in the queue.
    /// </summary>
    Task<IEnumerable<EssentiaBatch>> GetStalledAsync(DateTime cutoff, CancellationToken ct = default);

    /// <summary>
    /// Atomically transitions all batches in <paramref name="batchIds"/> from
    /// <see cref="EssentiaBatchStatus.Dispatched"/> to <see cref="EssentiaBatchStatus.TimedOut"/>.
    /// Returns the number of batches transitioned.
    /// </summary>
    Task<int> MarkTimedOutAsync(IEnumerable<Guid> batchIds, CancellationToken ct = default);

    /// <summary>
    /// The most recent <paramref name="limit"/> batches (by <c>CreatedAt</c> desc) with the
    /// number of files that succeeded, the number that failed and the total file count.
    /// </summary>
    Task<IReadOnlyList<EnrichmentBatchDto>> GetRecentBatchesAsync(int limit, CancellationToken ct = default);
}