using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using JasperFx.Core;
using KrtBank.Accounts.Contracts;
using KrtBank.Accounts.IntegrationTests.Infrastructure;
using Wolverine;
using Wolverine.Tracking;

namespace KrtBank.Accounts.IntegrationTests;

/// <summary>
/// An Alteration or Removal evicts the cached Account through its own event, consumed from a durable
/// local queue (ADR 0002). The session waits for that local handler before reading again.
/// </summary>
[Collection(typeof(TrackedActivityCollection))]
public class AccountCacheInvalidationTests(KrtBankApiFactory factory)
{
    private const string Accounts = "/api/v1/accounts";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Read_GivenCachedAccountThenChanged_ThenReturnsTheChangedAccount()
    {
        using var client = factory.CreateClient();
        var id = await OpenAsync(client);
        (await ReadAsync(client, id)).GetProperty("holderName").GetString().Should().Be("Maria da Silva");

        var session = await TrackAsync(async () =>
            (await client.PutAsJsonAsync($"{Accounts}/{id}", new { holderName = "Maria Souza" }, Ct))
                .StatusCode.Should().Be(HttpStatusCode.NoContent));

        session.Executed.MessagesOf<AccountChanged>().Should().Contain(c => c.AccountId == id);
        var read = await client.GetAsync($"{Accounts}/{id}", Ct);
        read.Headers.ETag!.Tag.Should().Be("\"2\"");
        (await read.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("holderName").GetString()
            .Should().Be("Maria Souza");
    }

    [Fact]
    public async Task Read_GivenCachedAccountThenRemoved_ThenReturns404()
    {
        using var client = factory.CreateClient();
        var id = await OpenAsync(client);
        await ReadAsync(client, id);

        var session = await TrackAsync(async () =>
            (await client.DeleteAsync($"{Accounts}/{id}", Ct)).StatusCode.Should().Be(HttpStatusCode.NoContent));

        session.Executed.MessagesOf<AccountRemoved>().Should().Contain(r => r.AccountId == id);
        (await client.GetAsync($"{Accounts}/{id}", Ct)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    private async Task<ITrackedSession> TrackAsync(Func<Task> action) =>
        await factory.Services
            .TrackActivity()
            .Timeout(30.Seconds())
            .ExecuteAndWaitAsync((Func<IMessageContext, Task>)(_ => action()));

    private static async Task<JsonElement> ReadAsync(HttpClient client, Guid id)
    {
        var response = await client.GetAsync($"{Accounts}/{id}", Ct);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    private static async Task<Guid> OpenAsync(HttpClient client)
    {
        var response = await client.PostAsJsonAsync(
            Accounts, new { holderName = "Maria da Silva", cpf = CpfGenerator.Next() }, Ct);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();
    }
}
