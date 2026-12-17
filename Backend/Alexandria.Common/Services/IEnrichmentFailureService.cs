using Alexandria.Dto.Enrichment;

namespace Alexandria.Common.Services;

public interface IEnrichmentFailureService
{
    /// <summary>
    /// The files whose newest analysis attempt failed, with why and when each is tried again.
    /// </summary>
    Task<EnrichmentFailuresResponse> GetFailuresAsync(int page, int pageSize, CancellationToken ct);
}
