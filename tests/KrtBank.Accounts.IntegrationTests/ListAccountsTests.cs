using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using KrtBank.Accounts.IntegrationTests.Infrastructure;

namespace KrtBank.Accounts.IntegrationTests;

public class ListAccountsTests(KrtBankApiFactory factory)
{
    private const string Accounts = "/api/v1/accounts";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task List_GivenMaskedCpfFilter_ThenReturnsOnlyThatAccount()
    {
        using var client = factory.CreateClient();
        var cpf = CpfGenerator.Next();
        var id = await Open(client, cpf);
        await Open(client, CpfGenerator.Next());

        var response = await client.GetAsync($"{Accounts}?cpf={Mask(cpf)}", Ct);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        body.GetProperty("totalCount").GetInt32().Should().Be(1);
        body.GetProperty("page").GetInt32().Should().Be(1);
        body.GetProperty("pageSize").GetInt32().Should().Be(20);
        var item = body.GetProperty("items").EnumerateArray().Should().ContainSingle().Subject;
        item.GetProperty("id").GetGuid().Should().Be(id);
        item.GetProperty("cpf").GetString().Should().Be(cpf);
        item.GetProperty("status").GetString().Should().Be("Active");
    }

    private static async Task<Guid> Open(HttpClient client, string cpf)
    {
        var response = await client.PostAsJsonAsync(Accounts, new { holderName = "Maria da Silva", cpf }, Ct);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        return body.GetProperty("id").GetGuid();
    }

    private static string Mask(string cpf) => $"{cpf[..3]}.{cpf[3..6]}.{cpf[6..9]}-{cpf[9..]}";
}
