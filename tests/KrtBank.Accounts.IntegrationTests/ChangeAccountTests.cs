using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using JasperFx.Core;
using KrtBank.Accounts.Contracts;
using KrtBank.Accounts.IntegrationTests.Infrastructure;
using Npgsql;
using Wolverine;
using Wolverine.Tracking;

namespace KrtBank.Accounts.IntegrationTests;

/// <summary>
/// Concurrent <c>TrackActivity</c> sessions on the shared host time each other out, so tests that
/// track published messages run alone.
/// </summary>
[CollectionDefinition(DisableParallelization = true)]
public sealed class TrackedActivityCollection;

[Collection(typeof(TrackedActivityCollection))]
public class ChangeAccountTests(KrtBankApiFactory factory)
{
    private const string Accounts = "/api/v1/accounts";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ChangeHolderName_GivenNewName_ThenReturns204WithNewETagAndPublishesAccountChanged()
    {
        using var client = factory.CreateClient();
        var (id, cpf) = await OpenAsync(client);
        HttpResponseMessage response = null!;

        var session = await TrackAsync(async () =>
            response = await client.PutAsJsonAsync($"{Accounts}/{id}", new { holderName = "Maria Souza" }, Ct));

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        response.Headers.ETag!.Tag.Should().Be("\"2\"");
        var envelope = ToRabbitMq(session).Single(e => e.Message is AccountChanged c && c.AccountId == id);
        envelope.Destination!.ToString().Should().Contain(AccountEventTopology.AccountChangedExchange);
        envelope.MessageType.Should().Be("account-changed.v1");
        envelope.Message.Should().BeEquivalentTo(new
        {
            Change = AccountChange.HolderNameChanged,
            HolderName = "Maria Souza",
            Cpf = cpf,
            Status = AccountStatus.Active,
            AccountVersion = 2,
        });

        var read = await client.GetAsync($"{Accounts}/{id}", Ct);
        read.Headers.ETag!.Tag.Should().Be("\"2\"");
        (await read.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("holderName").GetString()
            .Should().Be("Maria Souza");
    }

    [Fact]
    public async Task ChangeHolderName_GivenCpfInBody_ThenCpfIsNotChanged()
    {
        using var client = factory.CreateClient();
        var (id, cpf) = await OpenAsync(client);

        var response = await client.PutAsJsonAsync(
            $"{Accounts}/{id}", new { holderName = "Maria Souza", cpf = CpfGenerator.Next() }, Ct);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        var read = await client.GetFromJsonAsync<JsonElement>($"{Accounts}/{id}", Ct);
        read.GetProperty("cpf").GetString().Should().Be(cpf);
    }

    [Fact]
    public async Task Activate_GivenAccountJustDeactivated_ThenEachStepReturns204WithNextETagAndPublishesItsChange()
    {
        using var client = factory.CreateClient();
        var (id, _) = await OpenAsync(client);
        HttpResponseMessage deactivated = null!, activated = null!;

        var session = await TrackAsync(async () =>
        {
            deactivated = await client.PostAsync($"{Accounts}/{id}/deactivate", null, Ct);
            activated = await client.PostAsync($"{Accounts}/{id}/activate", null, Ct);
        });

        deactivated.StatusCode.Should().Be(HttpStatusCode.NoContent);
        deactivated.Headers.ETag!.Tag.Should().Be("\"2\"");
        activated.StatusCode.Should().Be(HttpStatusCode.NoContent);
        activated.Headers.ETag!.Tag.Should().Be("\"3\"");
        ToRabbitMq(session).Select(e => e.Message).OfType<AccountChanged>().Where(c => c.AccountId == id)
            .Select(c => (c.Change, c.Status, c.AccountVersion))
            .Should().BeEquivalentTo([
                (AccountChange.Deactivated, AccountStatus.Inactive, 2),
                (AccountChange.Activated, AccountStatus.Active, 3),
            ]);
    }

    [Fact]
    public async Task Activate_GivenActiveAccount_ThenReturns204WithSameETagAndPublishesNothing()
    {
        using var client = factory.CreateClient();
        var (id, _) = await OpenAsync(client);
        HttpResponseMessage activated = null!, renamed = null!;

        var session = await TrackAsync(async () =>
        {
            activated = await client.PostAsync($"{Accounts}/{id}/activate", null, Ct);
            renamed = await client.PutAsJsonAsync($"{Accounts}/{id}", new { holderName = "Maria da Silva" }, Ct);
        });

        activated.StatusCode.Should().Be(HttpStatusCode.NoContent);
        activated.Headers.ETag!.Tag.Should().Be("\"1\"");
        renamed.StatusCode.Should().Be(HttpStatusCode.NoContent);
        renamed.Headers.ETag!.Tag.Should().Be("\"1\"");
        session.Sent.MessagesOf<AccountChanged>().Should().NotContain(c => c.AccountId == id);
    }

    [Fact]
    public async Task ChangeHolderName_GivenMatchingIfMatch_ThenReturns204()
    {
        using var client = factory.CreateClient();
        var (id, _) = await OpenAsync(client);

        using var request = new HttpRequestMessage(HttpMethod.Put, $"{Accounts}/{id}")
        {
            Content = JsonContent.Create(new { holderName = "Maria Souza" }),
        };
        request.Headers.IfMatch.ParseAdd("\"1\"");
        var response = await client.SendAsync(request, Ct);

        response.StatusCode.Should().Be(HttpStatusCode.NoContent);
        response.Headers.ETag!.Tag.Should().Be("\"2\"");
    }

    [Theory]
    [InlineData("\"7\"")]
    [InlineData("\"not-a-version\"")]
    public async Task Deactivate_GivenDivergentIfMatch_ThenReturns412AndChangesNothing(string ifMatch)
    {
        using var client = factory.CreateClient();
        var (id, _) = await OpenAsync(client);

        using var request = new HttpRequestMessage(HttpMethod.Post, $"{Accounts}/{id}/deactivate");
        request.Headers.IfMatch.ParseAdd(ifMatch);
        var response = await client.SendAsync(request, Ct);

        await ShouldBeProblem(response, HttpStatusCode.PreconditionFailed, "account.precondition_failed");
        var read = await client.GetAsync($"{Accounts}/{id}", Ct);
        read.Headers.ETag!.Tag.Should().Be("\"1\"");
    }

    [Fact]
    public async Task Activate_GivenUnknownId_ThenReturns404WithCode()
    {
        using var client = factory.CreateClient();

        var response = await client.PostAsync($"{Accounts}/{Guid.CreateVersion7()}/activate", null, Ct);

        await ShouldBeProblem(response, HttpStatusCode.NotFound, "account.not_found");
    }

    [Theory]
    [InlineData("PUT", "")]
    [InlineData("POST", "/activate")]
    [InlineData("POST", "/deactivate")]
    public async Task ChangeHolderNameActivateOrDeactivate_GivenRemovedAccount_ThenReturns404WithCode(string method, string suffix)
    {
        using var client = factory.CreateClient();
        var (id, _) = await OpenAsync(client);
        (await client.DeleteAsync($"{Accounts}/{id}", Ct)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        using var request = new HttpRequestMessage(new HttpMethod(method), $"{Accounts}/{id}{suffix}")
        {
            Content = method == "PUT" ? JsonContent.Create(new { holderName = "Maria Souza" }) : null,
        };
        var response = await client.SendAsync(request, Ct);

        await ShouldBeProblem(response, HttpStatusCode.NotFound, "account.not_found");
    }

    [Fact]
    public async Task ChangeHolderName_GivenInvalidName_ThenReturns400WithCode()
    {
        using var client = factory.CreateClient();
        var (id, _) = await OpenAsync(client);

        var response = await client.PutAsJsonAsync($"{Accounts}/{id}", new { holderName = "M4ria" }, Ct);

        await ShouldBeProblem(response, HttpStatusCode.BadRequest, "account.invalid_holder_name");
    }

    [Fact]
    public async Task ChangeHolderName_GivenMissingName_ThenReturns400ValidationProblem()
    {
        using var client = factory.CreateClient();
        var (id, _) = await OpenAsync(client);

        var response = await client.PutAsJsonAsync($"{Accounts}/{id}", new { }, Ct);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).TryGetProperty("errors", out _).Should().BeTrue();
    }

    /// <summary>
    /// A concurrent writer (another API instance) holds the row and commits a new Version while this
    /// request is waiting to update it: EF's concurrency token sees zero affected rows.
    /// </summary>
    [Fact]
    public async Task Deactivate_GivenConcurrentWriterCommitsFirst_ThenReturns409WithCode()
    {
        using var client = factory.CreateClient();
        var (id, _) = await OpenAsync(client);

        await using var connection = new NpgsqlConnection(factory.PostgresConnectionString);
        await connection.OpenAsync(Ct);
        await using var transaction = await connection.BeginTransactionAsync(Ct);
        await using (var concurrentWrite = new NpgsqlCommand(
            "UPDATE accounts.accounts SET version = version + 1 WHERE id = @id", connection, transaction))
        {
            concurrentWrite.Parameters.AddWithValue("id", id);
            (await concurrentWrite.ExecuteNonQueryAsync(Ct)).Should().Be(1);
        }

        var request = client.PostAsync($"{Accounts}/{id}/deactivate", null, Ct);
        await WaitUntilBlockedOnRowLockAsync(connection);
        await transaction.CommitAsync(Ct);
        var response = await request;

        await ShouldBeProblem(response, HttpStatusCode.Conflict, "account.concurrency_conflict");
        var read = await client.GetFromJsonAsync<JsonElement>($"{Accounts}/{id}", Ct);
        read.GetProperty("status").GetString().Should().Be("Active");
    }

    /// <summary>
    /// The envelopes published to RabbitMQ. <c>AccountChanged</c> is also sent to the local
    /// cache-invalidation queue, so <c>session.Sent</c> holds one envelope per destination.
    /// </summary>
    private static IEnumerable<Envelope> ToRabbitMq(ITrackedSession session) =>
        session.Sent.Envelopes().Where(e => e.Destination?.Scheme == "rabbitmq");

    private async Task<ITrackedSession> TrackAsync(Func<Task> action) =>
        await factory.Services
            .TrackActivity()
            .Timeout(30.Seconds())
            .ExecuteAndWaitAsync((Func<IMessageContext, Task>)(_ => action()));

    private static async Task<(Guid Id, string Cpf)> OpenAsync(HttpClient client)
    {
        var cpf = CpfGenerator.Next();
        var response = await client.PostAsJsonAsync(Accounts, new { holderName = "Maria da Silva", cpf }, Ct);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var id = (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();
        return (id, cpf);
    }

    /// <summary>
    /// Waits until another backend is waiting on a lock held by <paramref name="blocker"/>. Polls from its own
    /// connection: inside the blocker's transaction, <c>pg_stat_activity</c> is a frozen snapshot.
    /// </summary>
    private async Task WaitUntilBlockedOnRowLockAsync(NpgsqlConnection blocker)
    {
        await using var connection = new NpgsqlConnection(factory.PostgresConnectionString);
        await connection.OpenAsync(Ct);
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (DateTime.UtcNow < deadline)
        {
            await using var command = new NpgsqlCommand(
                "SELECT count(*) FROM pg_stat_activity WHERE @blocker = ANY(pg_blocking_pids(pid))", connection);
            command.Parameters.AddWithValue("blocker", blocker.ProcessID);
            if ((long)(await command.ExecuteScalarAsync(Ct))! > 0)
            {
                return;
            }

            await Task.Delay(50, Ct);
        }

        throw new TimeoutException("The request never blocked on the Account row.");
    }

    private static async Task ShouldBeProblem(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        response.StatusCode.Should().Be(status);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        problem.GetProperty("code").GetString().Should().Be(code);
        problem.GetProperty("traceId").GetString().Should().NotBeNullOrWhiteSpace();
    }
}
