using KrtBank.Accounts.Api.Errors;
using KrtBank.Accounts.Application;
using KrtBank.Accounts.Application.Accounts;
using KrtBank.Accounts.Domain;
using KrtBank.Accounts.Domain.Accounts;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace KrtBank.Accounts.UnitTests.Api;

public class CodedExceptionHandlerTests
{
    private readonly IProblemDetailsService _problemDetails = Substitute.For<IProblemDetailsService>();
    private readonly CodedExceptionHandler _handler;
    private ProblemDetailsContext? _written;

    public CodedExceptionHandlerTests()
    {
        _problemDetails.TryWriteAsync(Arg.Do<ProblemDetailsContext>(c => _written = c)).Returns(true);
        _handler = new CodedExceptionHandler(_problemDetails, NullLogger<CodedExceptionHandler>.Instance);
    }

    [Fact]
    public async Task TryHandle_GivenMappedCode_ThenRespondsWithItsStatusAndCode()
    {
        var response = await Handle(AccountUseCaseErrors.CpfAlreadyRegistered());

        response.Status.Should().Be(StatusCodes.Status409Conflict);
        response.Code.Should().Be("account.cpf_already_registered");
    }

    [Fact]
    public async Task TryHandle_GivenRemovedAccount_ThenRespondsAsNotFound()
    {
        var response = await Handle(new DomainException(AccountErrorCodes.AccountRemoved, "The Account is removed."));

        response.Status.Should().Be(StatusCodes.Status404NotFound);
        response.Code.Should().Be("account.not_found");
    }

    [Fact]
    public async Task TryHandle_GivenUnmappedCode_ThenRespondsInternalError()
    {
        var response = await Handle(new UseCaseException("account.unmapped", "Nobody mapped this code."));

        response.Status.Should().Be(StatusCodes.Status500InternalServerError);
        response.Code.Should().Be("internal_error");
    }

    [Fact]
    public async Task TryHandle_GivenUncodedException_ThenRespondsInternalError()
    {
        var response = await Handle(new InvalidOperationException("boom"));

        response.Status.Should().Be(StatusCodes.Status500InternalServerError);
        response.Code.Should().Be("internal_error");
    }

    private async Task<(int Status, string? Code)> Handle(Exception exception)
    {
        var httpContext = new DefaultHttpContext();

        await _handler.TryHandleAsync(httpContext, exception, TestContext.Current.CancellationToken);

        _written.Should().NotBeNull();
        _written!.ProblemDetails.Status.Should().Be(httpContext.Response.StatusCode);
        return (httpContext.Response.StatusCode, _written.ProblemDetails.Extensions["code"] as string);
    }
}
