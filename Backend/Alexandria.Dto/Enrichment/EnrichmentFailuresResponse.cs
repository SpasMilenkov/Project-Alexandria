using Alexandria.Dto.Files;

namespace Alexandria.Dto.Enrichment;

/// <summary>
/// The files whose analysis is currently failed, across every account.
/// </summary>
/// <param name="Failures">One page of them, newest failure first.</param>
/// <param name="Reasons">Files per reason over all pages, most common first.</param>
/// <param name="NeedsRequeueCount">Files over all pages that are not retried automatically.</param>
/// <param name="MaxAttempts">Failed attempts after which automatic retries stop.</param>
public sealed record EnrichmentFailuresResponse(
    PaginatedResult<EnrichmentFailure> Failures,
    IReadOnlyList<EnrichmentFailureReasonCount> Reasons,
    int NeedsRequeueCount,
    int MaxAttempts);
