using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using KrtBank.Accounts.Contracts;
using KrtBank.Accounts.IntegrationTests.Infrastructure;
using RabbitMQ.Client;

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

        await using var connection = await new ConnectionFactory { Uri = new Uri(factory.RabbitMqConnectionString) }
            .CreateConnectionAsync(Ct);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: Ct);
        var queue = (await channel.QueueDeclareAsync(exclusive: true, cancellationToken: Ct)).QueueName;
        await channel.QueueBindAsync(queue, AccountEventTopology.AccountRemovedExchange, routingKey: "", cancellationToken: Ct);

        var removed = await client.DeleteAsync($"{Accounts}/{accountId}", Ct);

        removed.StatusCode.Should().Be(HttpStatusCode.NoContent);
        var payload = await ReceiveAsync(channel, queue, json => json.GetProperty("accountId").GetGuid() == accountId);
        payload.GetProperty("cpf").GetString().Should().Be(cpf);
        payload.GetProperty("holderName").GetString().Should().Be("Maria da Silva");
        payload.GetProperty("status").GetString().Should().Be("Active");
        payload.GetProperty("accountVersion").GetInt32().Should().Be(2);
        payload.GetProperty("eventId").GetGuid().Version.Should().Be(7);
        payload.GetProperty("removedAt").GetDateTimeOffset()
            .Should().Be(payload.GetProperty("occurredAt").GetDateTimeOffset());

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
    public async Task Remove_GivenStaleIfMatch_ThenReturns412AndKeepsTheAccount()
    {
        using var client = factory.CreateClient();
        var accountId = await OpenAsync(client, CpfGenerator.Next());
        (await client.PutAsJsonAsync($"{Accounts}/{accountId}", new { holderName = "Maria Souza" }, Ct))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        using var stale = new HttpRequestMessage(HttpMethod.Delete, $"{Accounts}/{accountId}");
        stale.Headers.IfMatch.ParseAdd("\"1\"");
        await ShouldBeProblem(await client.SendAsync(stale, Ct), HttpStatusCode.PreconditionFailed, "account.precondition_failed");
        (await client.GetAsync($"{Accounts}/{accountId}", Ct)).StatusCode.Should().Be(HttpStatusCode.OK);

        using var current = new HttpRequestMessage(HttpMethod.Delete, $"{Accounts}/{accountId}");
        current.Headers.IfMatch.ParseAdd("\"2\"");
        (await client.SendAsync(current, Ct)).StatusCode.Should().Be(HttpStatusCode.NoContent);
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

    private static async Task<JsonElement> ReceiveAsync(IChannel channel, string queue, Func<JsonElement, bool> match)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (DateTime.UtcNow < deadline)
        {
            var delivery = await channel.BasicGetAsync(queue, autoAck: true, Ct);
            if (delivery is null)
            {
                await Task.Delay(100, Ct);
                continue;
            }

            var json = JsonDocument.Parse(delivery.Body).RootElement;
            if (match(json))
            {
                return json;
            }
        }

        throw new TimeoutException($"No matching message arrived on {queue}.");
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
