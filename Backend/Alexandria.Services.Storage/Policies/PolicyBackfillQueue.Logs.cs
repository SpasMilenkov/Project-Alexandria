using Microsoft.Extensions.Logging;

namespace Alexandria.Services.Storage.Policies;

public sealed partial class PolicyBackfillQueue
{
    [LoggerMessage(Level = LogLevel.Information, Message = "Skipping backfill for policy {PolicyId}: autotagging is disabled.")]
    private static partial void LogEnrichmentSkippedDisabled(ILogger logger, Guid policyId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Skipping transcode backfill for policy {PolicyId}: adaptive streaming is disabled.")]
    private static partial void LogTranscodeSkippedDisabled(ILogger logger, Guid policyId);
}
