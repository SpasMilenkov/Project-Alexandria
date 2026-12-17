namespace Alexandria.Common.Policies;

/// <summary>
/// The errors an analysis attempt is stored with when no result came back. The admin dashboard
/// reads the reason back out of them, so the writers and the reader share one wording.
/// </summary>
public static class EnrichmentErrors
{
    public const string BatchTimedOut = "batch timed out";
    public const string OutputDirectoryMissing = "output directory missing";
    public const string OutputFileMissing = "output file missing";
    public const string MalformedOutput = "malformed per-file output";

    // Written by classificators/essentia/model_host.py, followed by the cause.
    public const string ModelLoadFailedPrefix = "model load failed";
    public const string ModelUnreachablePrefix = "could not reach the model process";
    public const string ModelExitedPrefix = "classifier process exited";
}
