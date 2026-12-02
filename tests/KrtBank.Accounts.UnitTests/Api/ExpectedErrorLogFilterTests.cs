using KrtBank.Accounts.Api.Errors;
using KrtBank.Accounts.Application;
using KrtBank.Accounts.Domain;
using Serilog.Events;
using Serilog.Parsing;

namespace KrtBank.Accounts.UnitTests.Api;

public class ExpectedErrorLogFilterTests
{
    private readonly ExpectedErrorLogFilter _filter = new();

    public static TheoryData<Exception> BusinessErrors() =>
    [
        new DomainException("account.invalid_cpf", "The CPF is invalid."),
        new UseCaseException("account.not_found", "Account was not found."),
    ];

    [Theory]
    [MemberData(nameof(BusinessErrors))]
    public void IsEnabled_GivenWolverineInvocationFailedWithBusinessError_ThenDropsIt(Exception exception)
    {
        _filter.IsEnabled(Event(ExpectedErrorLogFilter.WolverineInvocationFailedTemplate, exception)).Should().BeFalse();
    }

    [Fact]
    public void IsEnabled_GivenWolverineInvocationFailedWithUnexpectedError_ThenKeepsIt()
    {
        var exception = new InvalidOperationException("database is down");

        _filter.IsEnabled(Event(ExpectedErrorLogFilter.WolverineInvocationFailedTemplate, exception)).Should().BeTrue();
    }

    [Fact]
    public void IsEnabled_GivenBusinessErrorInAnotherLog_ThenKeepsIt()
    {
        var exception = new UseCaseException("account.not_found", "Account was not found.");

        _filter.IsEnabled(Event("Something else failed", exception)).Should().BeTrue();
    }

    private static LogEvent Event(string template, Exception exception) =>
        new(DateTimeOffset.UtcNow, LogEventLevel.Error, exception, new MessageTemplateParser().Parse(template), []);
}
