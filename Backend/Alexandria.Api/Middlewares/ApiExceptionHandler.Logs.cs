namespace Alexandria.Api.Middlewares;

public sealed partial class ApiExceptionHandler
{
    [LoggerMessage(31000, LogLevel.Information,
        "{Method} {Path} answered {StatusCode} after {ExceptionType}: {Reason}")]
    private static partial void LogDomainFailure(ILogger logger, string method, string path, int statusCode,
        string exceptionType, string reason);

    [LoggerMessage(31001, LogLevel.Information, "{Method} {Path} was a bad request ({StatusCode}): {Reason}")]
    private static partial void LogBadRequest(ILogger logger, string method, string path, int statusCode,
        string reason);

    [LoggerMessage(31002, LogLevel.Error, "{Method} {Path} failed with an unhandled exception (trace {TraceId})")]
    private static partial void LogUnhandled(ILogger logger, Exception exception, string method, string path,
        string traceId);

    [LoggerMessage(31003, LogLevel.Information, "{Method} {Path} was refused: the folder name is taken")]
    private static partial void LogFolderNameTaken(ILogger logger, string method, string path);
}