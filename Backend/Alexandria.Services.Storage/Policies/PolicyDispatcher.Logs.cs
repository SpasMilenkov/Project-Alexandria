using Microsoft.Extensions.Logging;

namespace Alexandria.Services.Storage.Policies;

public sealed partial class PolicyDispatcher
{
    [LoggerMessage(Level = LogLevel.Error,
        Message = "Failed to resolve policy for directory {DirectoryId} on file {FileId}.")]
    private static partial void LogPolicyResolutionFailed(ILogger logger, Exception ex, Guid directoryId, Guid fileId);

    [LoggerMessage(Level = LogLevel.Information,
        Message = "Queued {ActionType} job for file {FileId} via rule {RuleId}.")]
    private static partial void LogJobQueued(ILogger logger, string actionType, Guid fileId, Guid ruleId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Failed to dispatch rule {RuleId} for file {FileId}.")]
    private static partial void LogRuleDispatchFailed(ILogger logger, Exception ex, Guid ruleId, Guid fileId);

    [LoggerMessage(Level = LogLevel.Debug,
        Message = "Skipped backup rule {RuleId} for file {FileId}: backups are not available yet.")]
    private static partial void LogBackupRuleSkipped(ILogger logger, Guid ruleId, Guid fileId);

    [LoggerMessage(Level = LogLevel.Debug,
        Message = "Skipped transcode rule {RuleId} for file {FileId}: '{MimeType}' is not audio or video.")]
    private static partial void LogTranscodeRuleSkipped(ILogger logger, Guid ruleId, Guid fileId, string mimeType);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Skipped rule {RuleId} for file {FileId}: {Reason}")]
    private static partial void LogRuleDispatchSkipped(ILogger logger, Guid ruleId, Guid fileId, string reason);

    [LoggerMessage(Level = LogLevel.Warning,
        Message = "Could not queue reading the audio metadata of file {FileId}. Its genre tags wait until it is opened.")]
    private static partial void LogAudioMetadataQueueFailed(ILogger logger, Exception ex, Guid fileId);
}