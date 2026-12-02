using KrtBank.Accounts.Application;
using KrtBank.Accounts.Domain;
using Serilog.Core;
using Serilog.Events;

namespace KrtBank.Accounts.Api.Errors;

/// <summary>
/// Drops Wolverine's <c>Invocation of {Message} failed!</c> error when the failure is a business answer
/// (<see cref="DomainException"/> or <see cref="UseCaseException"/>): a 400/404/409/412 is not an error of the
/// service, and logging each one at Error with a stack trace buries the real errors. The request log line
/// still records the status; anything else (a 500) keeps its Wolverine error with the stack trace.
/// </summary>
internal sealed class ExpectedErrorLogFilter : ILogEventFilter
{
    internal const string WolverineInvocationFailedTemplate = "Invocation of {Message} failed!";

    public bool IsEnabled(LogEvent logEvent) =>
        !(logEvent.Exception is DomainException or UseCaseException
          && logEvent.MessageTemplate.Text == WolverineInvocationFailedTemplate);
}
