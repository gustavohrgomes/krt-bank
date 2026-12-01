using KrtBank.Accounts.Application;
using KrtBank.Accounts.Application.Accounts;
using KrtBank.Accounts.Domain;
using KrtBank.Accounts.Domain.Accounts;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace KrtBank.Accounts.Api.Errors;

/// <summary>
/// Global translation of exceptions into ProblemDetails (RFC 9457) carrying a stable <c>code</c>.
/// Add a row to <see cref="ErrorsByCode"/> when a new coded error appears; an unmapped code answers 500.
/// </summary>
internal sealed class CodedExceptionHandler(
    IProblemDetailsService problemDetails,
    ILogger<CodedExceptionHandler> logger) : IExceptionHandler
{
    public const string InternalErrorCode = "internal_error";
    private const string UnexpectedErrorDetail = "An unexpected error occurred.";

    /// <summary>
    /// HTTP status per error code. <c>PublicCode</c>/<c>PublicDetail</c>, when set, replace the code and message
    /// the client sees: a Removed Account looks nonexistent.
    /// </summary>
    private static readonly Dictionary<string, HttpError> ErrorsByCode = new()
    {
        [AccountErrorCodes.InvalidCpf] = new(StatusCodes.Status400BadRequest),
        [AccountErrorCodes.InvalidHolderName] = new(StatusCodes.Status400BadRequest),
        [AccountErrorCodes.AccountRemoved] = new(StatusCodes.Status404NotFound,
            AccountUseCaseErrors.NotFoundCode, "The Account was not found."),
        [AccountUseCaseErrors.NotFoundCode] = new(StatusCodes.Status404NotFound),
        [AccountUseCaseErrors.CpfAlreadyRegisteredCode] = new(StatusCodes.Status409Conflict),
        [AccountUseCaseErrors.ConcurrencyConflictCode] = new(StatusCodes.Status409Conflict),
        [AccountUseCaseErrors.PreconditionFailedCode] = new(StatusCodes.Status412PreconditionFailed),
    };

    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        var (status, code, detail) = Resolve(exception);

        if (status >= StatusCodes.Status500InternalServerError)
        {
            logger.LogError(exception, "Unhandled exception while processing {Path}", httpContext.Request.Path);
        }

        httpContext.Response.StatusCode = status;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails = new ProblemDetails
            {
                Status = status,
                Detail = detail,
                Extensions = { ["code"] = code },
            },
        });
    }

    private (int Status, string Code, string Detail) Resolve(Exception exception)
    {
        var (code, detail) = exception switch
        {
            DomainException e => (e.Code, e.Message),
            UseCaseException e => (e.Code, e.Message),
            _ => (InternalErrorCode, UnexpectedErrorDetail),
        };

        if (ErrorsByCode.TryGetValue(code, out var error))
        {
            return (error.Status, error.PublicCode ?? code, error.PublicDetail ?? detail);
        }

        if (code != InternalErrorCode)
        {
            // A coded error nobody mapped is a bug, not a client error: never guess 400.
            logger.LogError("Error code {Code} has no HTTP status mapped; responding 500", code);
        }

        return (StatusCodes.Status500InternalServerError, InternalErrorCode, UnexpectedErrorDetail);
    }

    private sealed record HttpError(int Status, string? PublicCode = null, string? PublicDetail = null);
}
