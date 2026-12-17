namespace Alexandria.Dto.Enrichment;

/// <summary>How many files are currently failed for one reason.</summary>
public sealed record EnrichmentFailureReasonCount(EnrichmentFailureReason Reason, int Count);
