using Alexandria.Data.Models;
using Alexandria.Dto.Enrichment;

namespace Alexandria.Common.Repositories;

public interface IEssentiaBatchFileRepository : IRepository<EssentiaBatchFile>
{
    /// <summary>
    /// Returns the batch-files for the given batch.
    /// </summary>
    Task<IEnumerable<EssentiaBatchFile>> GetByBatchAsync(Guid batchId, CancellationToken ct = default);

    /// <summary>
    /// Auto-tag sweep backstop: distinct, non-deleted file IDs whose newest enrichment
    /// outcome was a success (<c>JobStatus.Ready</c>) but which have no
    /// <c>FileTag</c> that analysis wrote or scored. Covers files whose enrichment committed
    /// but whose tag sync was lost (worker crash between commit and enqueue). A file that
    /// has any such tag is assumed already synced — partial facet coverage is
    /// legitimate (e.g. a facet the model couldn't tag), so it is not re-queued.
    /// </summary>
    Task<IEnumerable<Guid>> GetAutoTagBackstopCandidatesAsync(CancellationToken ct = default);

    /// <summary>
    /// Auto-tag sweep retry candidates: distinct, non-deleted file IDs whose newest
    /// enrichment attempt (any outcome) is a <c>Failed</c> linked job
    /// that is older than <paramref name="attemptCutoff"/> (the retry cooldown), and whose
    /// current version is not client-encrypted. Encrypted files can never be enriched, so
    /// they are never re-queued. Files that already failed <paramref name="maxFailedAttempts"/>
    /// times are left for an admin requeue instead of retrying forever.
    /// </summary>
    Task<IEnumerable<Guid>> GetAutoTagRetryCandidatesAsync(DateTime attemptCutoff, int maxFailedAttempts,
        CancellationToken ct = default);

    /// <summary>
    /// Every live file whose newest attempt failed, across all owners, newest failure first. Earlier
    /// failures of a file that has since succeeded or is being tried again are left out, and so are
    /// files whose current version is client-encrypted, since trying those again can't succeed.
    /// </summary>
    Task<IReadOnlyList<EnrichmentFailureRow>> GetCurrentFailuresAsync(CancellationToken ct = default);

    /// <summary>
    /// True when no later attempt exists for the file that <paramref name="jobId"/> analysed.
    /// </summary>
    Task<bool> IsNewestAttemptAsync(Guid jobId, CancellationToken ct = default);

    /// <summary>
    /// True while an enrichment attempt for the file is Queued or Processing, so a duplicate
    /// trigger would only analyse the same file a second time.
    /// </summary>
    Task<bool> HasAttemptInFlightAsync(Guid fileId, CancellationToken ct = default);

    /// <summary>
    /// Rule backfill candidates: live files sitting directly in one of
    /// <paramref name="directoryIds"/>, created strictly before
    /// <paramref name="predatingCutoff"/> (the rule or scope change timestamp), with no
    /// successful (<c>JobStatus.Ready</c>) enrichment job. Returns file id + MIME so
    /// the caller can reuse the per-file enrich idempotency checks. Only
    /// <paramref name="fileIds"/> when given. Subtree expansion is the caller's job (see the
    /// directory repository's subtree helper).
    /// </summary>
    Task<IReadOnlyList<EnrichmentBackfillCandidate>> GetEnrichmentBackfillCandidatesAsync(
        IReadOnlyCollection<Guid> directoryIds,
        DateTime predatingCutoff,
        IReadOnlyCollection<Guid>? fileIds,
        CancellationToken ct = default);

    /// <summary>
    /// Live queue depth: batch-files belonging to non-terminal (dispatched) batches,
    /// counted per (backbone, file status).
    /// </summary>
    Task<IReadOnlyList<EnrichmentQueueDepthDto>> GetQueueDepthAsync(CancellationToken ct = default);

    /// <summary>
    /// Batch-files still <c>Queued</c> inside a dispatched batch that were created before
    /// <paramref name="olderThan"/>, for the admin "stuck" panel. Left out while the backbone has
    /// completed a batch since then, because those files are only waiting for their turn.
    /// </summary>
    Task<IReadOnlyList<EnrichmentStuckDto>> GetStuckAsync(DateTime olderThan, CancellationToken ct = default);

    /// <summary>
    /// Terminal batch-file outcomes whose job finished between <paramref name="from"/>
    /// (inclusive) and <paramref name="to"/> (exclusive), bucketed per backbone by the job's
    /// <c>CompletedAt</c> via Postgres <c>date_trunc</c>. See
    /// <see cref="EnrichmentFailureRatePointDto"/> for the rate definition.
    /// </summary>
    Task<IReadOnlyList<EnrichmentFailureRatePointDto>> GetFailureRateAsync(
        DateTime from,
        DateTime to,
        EnrichmentBucket bucket,
        CancellationToken ct = default);

    /// <summary>
    /// Per-backbone avg/median/max duration (seconds) over terminal batch-files. Median via
    /// raw <c>PERCENTILE_CONT(0.5)</c> — interpolated SQL, never client-side eval.
    /// </summary>
    Task<IReadOnlyList<EnrichmentDurationDto>> GetDurationAsync(CancellationToken ct = default);
}
