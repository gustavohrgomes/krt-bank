using KrtBank.Accounts.Application;
using KrtBank.Accounts.Application.Accounts;
using KrtBank.Accounts.Domain;
using KrtBank.Accounts.Domain.Accounts;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace KrtBank.Accounts.Api.Errors;

/// <summary>
/// Global translation of exceptions into ProblemDetails (RFC 9457) carrying a stable <c>code</c>.
/// Add a row to <see cref="StatusByCode"/> when a new coded error appears.
/// </summary>
internal sealed class CodedExceptionHandler(
    IProblemDetailsService problemDetails,
    ILogger<CodedExceptionHandler> logger) : IExceptionHandler
{
    public const string InternalErrorCode = "internal_error";
    private const string UnexpectedErrorDetail = "An unexpected error occurred.";

    private static readonly Dictionary<string, int> StatusByCode = new()
    {
        [AccountErrorCodes.InvalidCpf] = StatusCodes.Status400BadRequest,
        [AccountErrorCodes.InvalidHolderName] = StatusCodes.Status400BadRequest,
        [AccountUseCaseErrors.NotFoundCode] = StatusCodes.Status404NotFound,
        [AccountUseCaseErrors.CpfAlreadyRegisteredCode] = StatusCodes.Status409Conflict,
        [AccountUseCaseErrors.ConcurrencyConflictCode] = StatusCodes.Status409Conflict,
        [AccountUseCaseErrors.PreconditionFailedCode] = StatusCodes.Status412PreconditionFailed,
    };

    /// <summary>Domain codes rewritten before reaching the client: a Removed Account looks nonexistent.</summary>
    private static readonly Dictionary<string, (string Code, string Detail)> PublicErrorByCode = new()
    {
        [AccountErrorCodes.AccountRemoved] = (AccountUseCaseErrors.NotFoundCode, "The Account was not found."),
    };

    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        var (code, detail) = exception switch
        {
            DomainException e => (e.Code, e.Message),
            UseCaseException e => (e.Code, e.Message),
            _ => (InternalErrorCode, UnexpectedErrorDetail),
        };

        if (PublicErrorByCode.TryGetValue(code, out var publicError))
        {
            (code, detail) = publicError;
        }

        if (code != InternalErrorCode && !StatusByCode.ContainsKey(code))
        {
            // A coded error nobody mapped is a bug, not a client error: never guess 400.
            logger.LogError("Error code {Code} has no HTTP status mapped; responding 500", code);
            (code, detail) = (InternalErrorCode, UnexpectedErrorDetail);
        }

        var status = code == InternalErrorCode
            ? StatusCodes.Status500InternalServerError
            : StatusByCode[code];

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
}
