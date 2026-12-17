using Alexandria.Common.Config;
using Alexandria.Common.Policies;
using Alexandria.Common.Repositories;
using Alexandria.Common.Services;
using Alexandria.Dto.Enrichment;
using Alexandria.Dto.Files;
using Microsoft.Extensions.Options;

namespace Alexandria.Services.Storage.AutoTagging;

public class EnrichmentFailureService(
    IEssentiaBatchFileRepository batchFiles,
    IOptions<AutoTaggingOptions> taggingOptions,
    IOptions<ProcessingCapabilities> capabilities) : IEnrichmentFailureService
{
    public async Task<EnrichmentFailuresResponse> GetFailuresAsync(int page, int pageSize, CancellationToken ct)
    {
        var rows = await batchFiles.GetCurrentFailuresAsync(ct);
        var failures = rows.Select(ToFailure).ToList();

        var reasons = failures
            .GroupBy(f => f.Reason)
            .Select(g => new EnrichmentFailureReasonCount(g.Key, g.Count()))
            .OrderByDescending(r => r.Count)
            .ThenBy(r => r.Reason)
            .ToList();

        var pageOfFailures = new PaginatedResult<EnrichmentFailure>
        {
            Items = failures.Skip((page - 1) * pageSize).Take(pageSize).ToList(),
            CurrentPage = page,
            PageSize = pageSize,
            TotalCount = failures.Count,
            TotalPages = (int)Math.Ceiling(failures.Count / (double)pageSize)
        };

        return new EnrichmentFailuresResponse(
            pageOfFailures,
            reasons,
            failures.Count(f => f.NextAttemptAt is null),
            JobRetryPolicy.MaxAutoRetries);
    }

    private EnrichmentFailure ToFailure(EnrichmentFailureRow row) =>
        new(
            row.FileId,
            row.JobId,
            row.Backbone,
            ReasonFor(row.ErrorDetail),
            row.ErrorDetail,
            row.FailedAttempts,
            row.LastAttemptAt,
            NextAttemptAt(row));

    // Follows the auto-tag sweep, which is what retries failed files.
    private DateTime? NextAttemptAt(EnrichmentFailureRow row)
    {
        var retriesAutomatically = capabilities.Value.AutoTaggingActive
                                   && row.FailedAttempts < JobRetryPolicy.MaxAutoRetries;

        return retriesAutomatically ? row.LastAttemptAt + taggingOptions.Value.RetryCooldown : null;
    }

    internal static EnrichmentFailureReason ReasonFor(string? error)
    {
        switch (error)
        {
            case EnrichmentErrors.BatchTimedOut:
                return EnrichmentFailureReason.TimedOut;
            case EnrichmentErrors.OutputDirectoryMissing:
            case EnrichmentErrors.OutputFileMissing:
            case EnrichmentErrors.MalformedOutput:
                return EnrichmentFailureReason.NoResult;
        }

        var modelUnavailable = error is not null
                               && (error.StartsWith(EnrichmentErrors.ModelLoadFailedPrefix, StringComparison.Ordinal)
                                   || error.StartsWith(EnrichmentErrors.ModelUnreachablePrefix, StringComparison.Ordinal)
                                   || error.StartsWith(EnrichmentErrors.ModelExitedPrefix, StringComparison.Ordinal));

        return modelUnavailable ? EnrichmentFailureReason.ModelUnavailable : EnrichmentFailureReason.AnalysisFailed;
    }
}
