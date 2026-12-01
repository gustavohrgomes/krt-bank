using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using KrtBank.Accounts.IntegrationTests.Infrastructure;
using Npgsql;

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
