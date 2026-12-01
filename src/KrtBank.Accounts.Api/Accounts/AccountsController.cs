using KrtBank.Accounts.Application.Accounts;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;
using Wolverine;

namespace KrtBank.Accounts.Api.Accounts;

/// <summary>Thin HTTP adapter: translates requests into messages for Wolverine and back.</summary>
[ApiController]
[Route("api/v1/accounts")]
[Produces("application/json")]
public sealed class AccountsController(IMessageBus bus) : ControllerBase
{
    /// <summary>Opens an Account for a Holder.</summary>
    [HttpPost]
    [ProducesResponseType<AccountResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict, "application/problem+json")]
    public async Task<IActionResult> Open(OpenAccountRequest request, CancellationToken cancellationToken)
    {
        var account = await bus.InvokeAsync<AccountDetails>(
            new OpenAccount(request.HolderName!, request.Cpf!), cancellationToken);

        Response.Headers[HeaderNames.ETag] = AccountETag.From(account.Version);
        return CreatedAtAction(nameof(Get), new { id = account.Id }, AccountResponse.From(account));
    }

    /// <summary>Reads an Account by its Id.</summary>
    [HttpGet("{id:guid}")]
    [ProducesResponseType<AccountResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Get(Guid id, CancellationToken cancellationToken)
    {
        var account = await bus.InvokeAsync<AccountDetails>(new GetAccount(id), cancellationToken);

        Response.Headers[HeaderNames.ETag] = AccountETag.From(account.Version);
        return Ok(AccountResponse.From(account));
    }

    /// <summary>Lists Accounts, newest first, with offset pagination and optional filters.</summary>
    [HttpGet]
    [ProducesResponseType<AccountPageResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest, "application/problem+json")]
    public async Task<IActionResult> List([FromQuery] ListAccountsRequest request, CancellationToken cancellationToken)
    {
        var page = await bus.InvokeAsync<AccountPage>(request.ToQuery(), cancellationToken);
        return Ok(AccountPageResponse.From(page));
    }

    /// <summary>Removes an Account (logical deletion, irreversible). It then answers 404 everywhere.</summary>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound, "application/problem+json")]
    public async Task<IActionResult> Remove(Guid id, CancellationToken cancellationToken)
    {
        await bus.InvokeAsync(new RemoveAccount(id), cancellationToken);
        return NoContent();
    }
}
