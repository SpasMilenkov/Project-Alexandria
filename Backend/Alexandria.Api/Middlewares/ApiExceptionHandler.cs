using Alexandria.Common.Exceptions;
using Alexandria.Data.Configurations;
using FastEndpoints;
using FluentValidation.Results;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Alexandria.Api.Middlewares;

/// <summary>
/// Turns an exception that escaped an endpoint into a response. Domain exceptions map to their
/// status code and go out in the error shape endpoints already send, so the frontend reads both
/// the same way. Anything else is a server fault: it is logged in full and the caller only learns
/// that something went wrong.
/// </summary>
public sealed partial class ApiExceptionHandler(ILogger<ApiExceptionHandler> logger) : IExceptionHandler
{
    /// <summary>
    /// The key for errors not tied to a request field. FastEndpoints is configured with the same
    /// value, since its option can be set but not read back.
    /// </summary>
    internal const string GeneralErrorsField = "GeneralErrors";

    private const string ServerFailureMessage = "Something went wrong on the server.";
    private const string FolderNameTakenMessage = "A folder with this name already exists here.";

    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken ct)
    {
        if (exception is DomainException domainException)
        {
            await WriteDomainErrorAsync(httpContext, domainException, ct);
            return true;
        }

        // Kestrel answers these itself (an oversized body is a 413), so keep its status.
        if (exception is BadHttpRequestException badRequest)
        {
            LogBadRequest(logger, httpContext.Request.Method, httpContext.Request.Path, badRequest.StatusCode,
                badRequest.Message);

            await SendErrorsAsync(httpContext, [new DomainError(null, badRequest.Message)], badRequest.StatusCode, ct);
            return true;
        }

        // The database has the last word on folder names: two requests can pass the name check at
        // the same moment, and moving, restoring and uploading folders don't check first.
        if (IsTakenFolderName(exception))
        {
            LogFolderNameTaken(logger, httpContext.Request.Method, httpContext.Request.Path);

            await SendErrorsAsync(httpContext, [new DomainError(null, FolderNameTakenMessage)],
                StatusCodes.Status409Conflict, ct);
            return true;
        }

        LogUnhandled(logger, exception, httpContext.Request.Method, httpContext.Request.Path,
            httpContext.TraceIdentifier);

        await SendErrorsAsync(httpContext, [new DomainError(null, ServerFailureMessage)],
            StatusCodes.Status500InternalServerError, ct);

        return true;
    }

    internal static int StatusCodeFor(DomainException exception) => exception switch
    {
        NotFoundException => StatusCodes.Status404NotFound,
        ConflictException => StatusCodes.Status409Conflict,
        RuleViolationException => StatusCodes.Status422UnprocessableEntity,
        InvalidInputException => StatusCodes.Status400BadRequest,
        LimitReachedException => StatusCodes.Status429TooManyRequests,
        UnavailableException => StatusCodes.Status503ServiceUnavailable,
        _ => StatusCodes.Status500InternalServerError,
    };

    private static bool IsTakenFolderName(Exception exception)
    {
        // Saving entities wraps the database error, running SQL directly doesn't.
        var databaseError = exception is DbUpdateException ? exception.InnerException : exception;

        return databaseError is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: DirectoryConfiguration.LiveNameIndex,
        };
    }

    private async Task WriteDomainErrorAsync(HttpContext httpContext, DomainException exception,
        CancellationToken ct)
    {
        var statusCode = StatusCodeFor(exception);

        LogDomainFailure(logger, httpContext.Request.Method, httpContext.Request.Path, statusCode,
            exception.GetType().Name, exception.Message);

        // An empty 404 matches what endpoints send, lets the frontend show its own wording, and
        // keeps record ids out of the response.
        if (statusCode == StatusCodes.Status404NotFound)
        {
            httpContext.Response.StatusCode = statusCode;
            return;
        }

        await SendErrorsAsync(httpContext, exception.Errors, statusCode, ct);
    }

    private static Task SendErrorsAsync(HttpContext httpContext, IReadOnlyList<DomainError> errors, int statusCode,
        CancellationToken ct)
    {
        var failures = errors
            .Select(error => new ValidationFailure(error.Field ?? GeneralErrorsField, error.Message))
            .ToList();

        return httpContext.Response.SendErrorsAsync(failures, statusCode, cancellation: ct);
    }
}