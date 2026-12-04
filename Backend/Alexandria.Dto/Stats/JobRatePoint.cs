namespace Alexandria.Dto.Stats;

/// <summary>
/// Finished jobs in one bucket. Total counts terminal outcomes only, so cancelled jobs, a user's
/// decision rather than a system outcome, stay out of the rate.
/// </summary>
public sealed record JobRatePoint(DateTime BucketStart, int Total, int Failed)
{
    public double FailureRate => Total == 0 ? 0 : Math.Round(100.0 * Failed / Total, 2);
}
