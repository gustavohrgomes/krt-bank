using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using KrtBank.Accounts.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Wolverine;

namespace KrtBank.Accounts.IntegrationTests;

/// <summary>
/// The read by Id goes through the cache (ADR 0002). Writing straight to the database, behind the API's
/// back, tells a cached read (old data) from a database read (new data).
/// </summary>
public class AccountCacheTests(KrtBankApiFactory factory)
{
    private const string Accounts = "/api/v1/accounts";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Read_GivenAccountAlreadyRead_ThenServesTheCachedCopy()
    {
        using var client = factory.CreateClient();
        var (id, _) = await OpenAsync(client);
        (await ReadAsync(client, id)).GetProperty("holderName").GetString().Should().Be("Maria da Silva");

        await ExecuteSqlAsync("UPDATE accounts.accounts SET holder_name = 'Escrito Por Fora' WHERE id = @id", id);

        (await ReadAsync(client, id)).GetProperty("holderName").GetString().Should().Be("Maria da Silva");
    }

    /// <summary>
    /// README promise: with the database down, a cached Account is still served. A second API instance shares
    /// Redis (L2) with the main one but points at a database that refuses connections, so it can only answer
    /// from the cache. It fails with 500 if the read handler opens a database transaction.
    /// </summary>
    [Fact]
    public async Task Read_GivenAccountCachedAndDatabaseUnreachable_ThenServesTheCachedCopy()
    {
        using var client = factory.CreateClient();
        var (id, _) = await OpenAsync(client);
        await ReadAsync(client, id); // loads it into L1 + L2 (Redis)

        await using var databaseDown = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:Postgres", UnreachablePostgres);
            builder.UseSetting("Database:ApplyMigrationsOnStartup", "false");
            builder.ConfigureServices(services => services
                .DisableAllWolverineMessagePersistence()
                .DisableAllExternalWolverineTransports());
        });
        using var databaseDownClient = databaseDown.CreateClient();

        (await ReadAsync(databaseDownClient, id)).GetProperty("holderName").GetString().Should().Be("Maria da Silva");
        (await ReadAsync(databaseDownClient, id)).GetProperty("id").GetGuid().Should().Be(id); // now from its own L1
    }

    /// <summary>Nothing listens on port 1: every connection attempt is refused at once.</summary>
    private const string UnreachablePostgres =
        "Host=127.0.0.1;Port=1;Database=krtbank;Username=krtbank;Password=krtbank;Timeout=2";

    [Fact]
    public async Task Read_GivenEarlier404_ThenThe404WasNotCached()
    {
        using var client = factory.CreateClient();
        var (id, _) = await OpenAsync(client);
        await ExecuteSqlAsync("UPDATE accounts.accounts SET removed_at = now() WHERE id = @id", id);
        (await client.GetAsync($"{Accounts}/{id}", Ct)).StatusCode.Should().Be(HttpStatusCode.NotFound);

        await ExecuteSqlAsync("UPDATE accounts.accounts SET removed_at = NULL WHERE id = @id", id);

        (await ReadAsync(client, id)).GetProperty("id").GetGuid().Should().Be(id);
    }

    [Fact]
    public async Task List_GivenAccountAlreadyListed_ThenReadsTheDatabaseAgain()
    {
        using var client = factory.CreateClient();
        var (id, cpf) = await OpenAsync(client);
        (await ListHolderNameAsync(client, cpf)).Should().Be("Maria da Silva");

        await ExecuteSqlAsync("UPDATE accounts.accounts SET holder_name = 'Escrito Por Fora' WHERE id = @id", id);

        (await ListHolderNameAsync(client, cpf)).Should().Be("Escrito Por Fora");
    }

    private static async Task<string?> ListHolderNameAsync(HttpClient client, string cpf)
    {
        var page = await client.GetFromJsonAsync<JsonElement>($"{Accounts}?cpf={cpf}", Ct);
        return page.GetProperty("items")[0].GetProperty("holderName").GetString();
    }

    private async Task ExecuteSqlAsync(string sql, Guid id)
    {
        await using var connection = new NpgsqlConnection(factory.PostgresConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("id", id);
        (await command.ExecuteNonQueryAsync(Ct)).Should().Be(1);
    }

    private static async Task<JsonElement> ReadAsync(HttpClient client, Guid id)
    {
        var response = await client.GetAsync($"{Accounts}/{id}", Ct);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    private static async Task<(Guid Id, string Cpf)> OpenAsync(HttpClient client)
    {
        var cpf = CpfGenerator.Next();
        var response = await client.PostAsJsonAsync(Accounts, new { holderName = "Maria da Silva", cpf }, Ct);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var id = (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();
        return (id, cpf);
    }
}
