namespace Alexandria.Workers.Media;

public partial class EmbeddedGenreBackfillWorker
{
    [LoggerMessage(4310, LogLevel.Information, "Embedded genre backfill is off because automatic tagging is off")]
    private static partial void LogDisabled(ILogger logger);

    [LoggerMessage(4311, LogLevel.Information, "Embedded genre backfill changed {Changed} tag(s)")]
    private static partial void LogCompleted(ILogger logger, int changed);

    [LoggerMessage(4312, LogLevel.Error, "Embedded genre backfill failed; trying again in {RetryDelay}")]
    private static partial void LogFailed(ILogger logger, Exception ex, TimeSpan retryDelay);
}
