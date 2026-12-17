namespace Alexandria.Dto.Enrichment;

/// <summary>
/// A file whose newest analysis attempt failed. It carries no name, since most files belong to other
/// accounts than the admin's.
/// </summary>
/// <param name="JobId">The newest attempt's job, which is the one to requeue.</param>
/// <param name="FailedAttempts">Failed attempts that count towards the automatic retry limit.</param>
/// <param name="NextAttemptAt">
/// The earliest time the file is retried automatically, or null when only a requeue will.
/// </param>
public sealed record EnrichmentFailure(
    Guid FileId,
    Guid JobId,
    string Backbone,
    EnrichmentFailureReason Reason,
    string? ErrorDetail,
    int FailedAttempts,
    DateTime LastAttemptAt,
    DateTime? NextAttemptAt);
