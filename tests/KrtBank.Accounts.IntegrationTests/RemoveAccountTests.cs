using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using JasperFx.Core;
using KrtBank.Accounts.Contracts;
using KrtBank.Accounts.IntegrationTests.Infrastructure;
using Wolverine;
using Wolverine.Tracking;

namespace KrtBank.Accounts.IntegrationTests;

public class RemoveAccountTests(KrtBankApiFactory factory)
{
    private const string Accounts = "/api/v1/accounts";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Remove_GivenLiveAccount_ThenReturns204PublishesAccountRemovedAndAccountIsGone()
    {
        using var client = factory.CreateClient();
        var cpf = CpfGenerator.Next();
        var accountId = await OpenAsync(client, cpf);

        var session = await factory.Services
            .TrackActivity()
            .Timeout(30.Seconds())
            .ExecuteAndWaitAsync((Func<IMessageContext, Task>)(async _ =>
            {
                var removed = await client.DeleteAsync($"{Accounts}/{accountId}", Ct);
                removed.StatusCode.Should().Be(HttpStatusCode.NoContent);
            }));

        var envelope = session.Sent.Envelopes().Single(e => e.Message is AccountRemoved r && r.AccountId == accountId);
        envelope.Destination!.ToString().Should().Contain(AccountEventTopology.AccountRemovedExchange);
        envelope.MessageType.Should().Be("account-removed.v1");
        var message = (AccountRemoved)envelope.Message!;
        message.Should().BeEquivalentTo(new
        {
            AccountId = accountId,
            HolderName = "Maria da Silva",
            Cpf = cpf,
            Status = AccountStatus.Active,
            AccountVersion = 2,
        });
        message.RemovedAt.Should().Be(message.OccurredAt);

        await ShouldBeProblem(await client.GetAsync($"{Accounts}/{accountId}", Ct), HttpStatusCode.NotFound, "account.not_found");
        await ShouldBeProblem(await client.DeleteAsync($"{Accounts}/{accountId}", Ct), HttpStatusCode.NotFound, "account.not_found");
    }

    [Fact]
    public async Task Remove_GivenUnknownAccount_ThenReturns404()
    {
        using var client = factory.CreateClient();

        var response = await client.DeleteAsync($"{Accounts}/{Guid.CreateVersion7()}", Ct);

        await ShouldBeProblem(response, HttpStatusCode.NotFound, "account.not_found");
    }

    [Fact]
    public async Task List_GivenRemovedAccount_ThenItIsNotListed()
    {
        using var client = factory.CreateClient();
        var cpf = CpfGenerator.Next();
        var accountId = await OpenAsync(client, cpf);
        (await client.DeleteAsync($"{Accounts}/{accountId}", Ct)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        var page = await client.GetFromJsonAsync<JsonElement>($"{Accounts}?cpf={cpf}", Ct);

        page.GetProperty("totalCount").GetInt32().Should().Be(0);
        page.GetProperty("items").GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task Open_GivenCpfOfRemovedAccount_ThenReturns409WithoutRevealingTheRemoval()
    {
        using var client = factory.CreateClient();
        var cpf = CpfGenerator.Next();
        var accountId = await OpenAsync(client, cpf);
        (await client.DeleteAsync($"{Accounts}/{accountId}", Ct)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        var reopened = await client.PostAsJsonAsync(Accounts, new { holderName = "Outra Pessoa", cpf }, Ct);

        var problem = await ShouldBeProblem(reopened, HttpStatusCode.Conflict, "account.cpf_already_registered");
        problem.GetProperty("detail").GetString().Should().Be("The CPF is already registered.");
    }

    private static async Task<Guid> OpenAsync(HttpClient client, string cpf)
    {
        var opened = await client.PostAsJsonAsync(Accounts, new { holderName = "Maria da Silva", cpf }, Ct);
        opened.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await opened.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();
    }

    private static async Task<JsonElement> ShouldBeProblem(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        response.StatusCode.Should().Be(status);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        problem.GetProperty("code").GetString().Should().Be(code);
        problem.GetProperty("traceId").GetString().Should().NotBeNullOrWhiteSpace();
        return problem;
    }
}
