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

    [Fact]
    public async Task List_GivenStatusFilter_ThenReturnsOnlyAccountsWithThatStatus()
    {
        using var client = factory.CreateClient();
        var cpf = CpfGenerator.Next();
        await Open(client, cpf);

        var active = await ReadPage(client, $"{Accounts}?status=Active&pageSize=100");
        var inactiveWithCpf = await ReadPage(client, $"{Accounts}?status=Inactive&cpf={cpf}");
        var activeWithCpf = await ReadPage(client, $"{Accounts}?status=Active&cpf={cpf}");

        active.GetProperty("items").EnumerateArray()
            .Should().NotBeEmpty()
            .And.OnlyContain(i => i.GetProperty("status").GetString() == "Active");
        inactiveWithCpf.GetProperty("totalCount").GetInt32().Should().Be(0);
        inactiveWithCpf.GetProperty("items").GetArrayLength().Should().Be(0);
        activeWithCpf.GetProperty("totalCount").GetInt32().Should().Be(1);
    }

    [Fact]
    public async Task List_GivenUnknownCpf_ThenReturnsNoItems()
    {
        using var client = factory.CreateClient();

        var body = await ReadPage(client, $"{Accounts}?cpf={CpfGenerator.Next()}");

        body.GetProperty("totalCount").GetInt32().Should().Be(0);
        body.GetProperty("items").GetArrayLength().Should().Be(0);
    }

    [Theory]
    [InlineData("pageSize=101", "pageSize")]
    [InlineData("pageSize=0", "pageSize")]
    [InlineData("page=0", "page")]
    [InlineData("status=Removed", "status")]
    public async Task List_GivenOutOfRangeQuery_ThenReturns400ValidationProblem(string query, string field)
    {
        using var client = factory.CreateClient();

        var response = await client.GetAsync($"{Accounts}?{query}", Ct);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        problem.GetProperty("errors").EnumerateObject().Select(e => e.Name)
            .Should().Contain(name => name.Equals(field, StringComparison.OrdinalIgnoreCase));
        problem.TryGetProperty("traceId", out _).Should().BeTrue();
    }

    [Fact]
    public async Task List_GivenInvalidCpf_ThenReturns400WithCode()
    {
        using var client = factory.CreateClient();

        var response = await client.GetAsync($"{Accounts}?cpf=111.111.111-11", Ct);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        problem.GetProperty("code").GetString().Should().Be("account.invalid_cpf");
    }

    private static async Task<JsonElement> ReadPage(HttpClient client, string url)
    {
        var response = await client.GetAsync(url, Ct);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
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
