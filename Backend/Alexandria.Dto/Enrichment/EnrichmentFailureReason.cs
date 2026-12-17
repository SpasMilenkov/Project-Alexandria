namespace Alexandria.Dto.Enrichment;

public enum EnrichmentFailureReason
{
    /// <summary>The batch had no result before the timeout sweep gave up on it.</summary>
    TimedOut,

    /// <summary>The classifier reported the batch done without a readable result for the file.</summary>
    NoResult,

    /// <summary>The model could not be loaded, or its process stopped mid-batch.</summary>
    ModelUnavailable,

    /// <summary>The classifier tried the file and could not read or analyse it.</summary>
    AnalysisFailed
}
