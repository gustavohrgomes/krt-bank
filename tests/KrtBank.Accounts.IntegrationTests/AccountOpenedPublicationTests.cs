using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using JasperFx.Core;
using KrtBank.Accounts.Contracts;
using KrtBank.Accounts.IntegrationTests.Infrastructure;
using RabbitMQ.Client;
using Wolverine;
using Wolverine.Tracking;

namespace KrtBank.Accounts.IntegrationTests;

public class AccountOpenedPublicationTests(KrtBankApiFactory factory)
{
    private const string Accounts = "/api/v1/accounts";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Open_GivenValidHolderAndCpf_ThenPublishesAccountOpenedToItsExchange()
    {
        using var client = factory.CreateClient();
        var cpf = CpfGenerator.Next();
        Guid accountId = default;

        var session = await factory.Services
            .TrackActivity()
            .Timeout(30.Seconds())
            .ExecuteAndWaitAsync((Func<IMessageContext, Task>)(async _ =>
            {
                var response = await client.PostAsJsonAsync(Accounts, new { holderName = "Maria da Silva", cpf }, Ct);
                response.StatusCode.Should().Be(HttpStatusCode.Created);
                accountId = (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();
            }));

        var envelope = session.Sent.Envelopes().Single(e => e.Message is AccountOpened o && o.AccountId == accountId);
        envelope.Destination!.ToString().Should().Contain(AccountEventTopology.AccountOpenedExchange);
        envelope.MessageType.Should().Be("account-opened.v1");
        envelope.Message.Should().BeEquivalentTo(new
        {
            AccountId = accountId,
            HolderName = "Maria da Silva",
            Cpf = cpf,
            Status = AccountStatus.Active,
            AccountVersion = 1,
        });
    }

    [Fact]
    public async Task Open_GivenConsumerQueueBoundToExchange_ThenItReceivesCamelCaseJsonWithStringEnums()
    {
        await using var connection = await new ConnectionFactory { Uri = new Uri(factory.RabbitMqConnectionString) }
            .CreateConnectionAsync(Ct);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: Ct);
        using var client = factory.CreateClient(); // ensures the API is up and the exchange is declared
        var queue = (await channel.QueueDeclareAsync(exclusive: true, cancellationToken: Ct)).QueueName;
        await channel.QueueBindAsync(queue, AccountEventTopology.AccountOpenedExchange, routingKey: "", cancellationToken: Ct);
        var cpf = CpfGenerator.Next();

        var response = await client.PostAsJsonAsync(Accounts, new { holderName = "Maria da Silva", cpf }, Ct);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var accountId = (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();

        var payload = await ReceiveAsync(channel, queue, json => json.GetProperty("accountId").GetGuid() == accountId);
        payload.GetProperty("cpf").GetString().Should().Be(cpf);
        payload.GetProperty("holderName").GetString().Should().Be("Maria da Silva");
        payload.GetProperty("status").GetString().Should().Be("Active");
        payload.GetProperty("accountVersion").GetInt32().Should().Be(1);
        payload.GetProperty("eventId").GetGuid().Version.Should().Be(7);
        payload.TryGetProperty("occurredAt", out _).Should().BeTrue();
        payload.TryGetProperty("createdAt", out _).Should().BeTrue();
        payload.TryGetProperty("updatedAt", out _).Should().BeTrue();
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
}
