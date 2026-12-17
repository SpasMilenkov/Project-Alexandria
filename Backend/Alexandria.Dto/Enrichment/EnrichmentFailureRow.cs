namespace Alexandria.Dto.Enrichment;

/// <summary>
/// A file whose newest analysis attempt failed, as stored.
/// </summary>
public sealed record EnrichmentFailureRow(
    Guid FileId,
    Guid JobId,
    string Backbone,
    string? ErrorDetail,
    int FailedAttempts,
    DateTime LastAttemptAt);
