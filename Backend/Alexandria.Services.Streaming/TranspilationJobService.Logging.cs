using Alexandria.Data.Models.Enumerators;
using Microsoft.Extensions.Logging;

namespace Alexandria.Services.Streaming;

public partial class TranspilationJobService
{
    [LoggerMessage(5000, LogLevel.Information,
        "Transpilation job {JobId} created for content object {ContentObjectId}")]
    private static partial void LogJobCreated(
        ILogger logger, Guid jobId, Guid contentObjectId);

    [LoggerMessage(5001, LogLevel.Information,
        "Transpilation job {JobId} status updated to {Status}")]
    private static partial void LogJobStatusUpdated(
        ILogger logger, Guid jobId, JobStatus status);

    [LoggerMessage(5005, LogLevel.Information,
        "Transpilation job {JobId} requeued")]
    private static partial void LogJobRequeued(
        ILogger logger, Guid jobId);

    [LoggerMessage(5006, LogLevel.Information,
        "Transpilation job {JobId} cancellation requested")]
    private static partial void LogJobCancellationRequested(
        ILogger logger, Guid jobId);
}