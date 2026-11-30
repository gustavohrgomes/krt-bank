using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using KrtBank.Accounts.IntegrationTests.Infrastructure;

namespace KrtBank.Accounts.IntegrationTests;

public class OpenAndReadAccountTests(KrtBankApiFactory factory)
{
    private const string Accounts = "/api/v1/accounts";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Open_GivenValidHolderAndCpf_ThenReturns201AndAccountIsReadable()
    {
        using var client = factory.CreateClient();
        var cpf = CpfGenerator.Next();

        var opened = await client.PostAsJsonAsync(Accounts, new { holderName = "Maria da Silva", cpf = Mask(cpf) }, Ct);

        opened.StatusCode.Should().Be(HttpStatusCode.Created);
        opened.Headers.ETag!.Tag.Should().Be("\"1\"");
        var body = await opened.Content.ReadFromJsonAsync<JsonElement>(Ct);
        var id = body.GetProperty("id").GetGuid();
        opened.Headers.Location!.AbsolutePath.Should().Be($"{Accounts}/{id}");
        body.GetProperty("holderName").GetString().Should().Be("Maria da Silva");
        body.GetProperty("cpf").GetString().Should().Be(cpf);
        body.GetProperty("status").GetString().Should().Be("Active");

        var read = await client.GetAsync(opened.Headers.Location, Ct);

        read.StatusCode.Should().Be(HttpStatusCode.OK);
        read.Headers.ETag!.Tag.Should().Be("\"1\"");
        var readBody = await read.Content.ReadFromJsonAsync<JsonElement>(Ct);
        readBody.GetProperty("id").GetGuid().Should().Be(id);
        readBody.GetProperty("cpf").GetString().Should().Be(cpf);
        readBody.GetProperty("status").GetString().Should().Be("Active");
        readBody.GetProperty("createdAt").GetDateTimeOffset()
            .Should().Be(body.GetProperty("createdAt").GetDateTimeOffset());
    }

    [Fact]
    public async Task Open_GivenCpfAlreadyRegistered_ThenReturns409WithCode()
    {
        using var client = factory.CreateClient();
        var cpf = CpfGenerator.Next();
        (await client.PostAsJsonAsync(Accounts, new { holderName = "Maria da Silva", cpf }, Ct))
            .StatusCode.Should().Be(HttpStatusCode.Created);

        var duplicate = await client.PostAsJsonAsync(Accounts, new { holderName = "Outra Pessoa", cpf = Mask(cpf) }, Ct);

        await ShouldBeProblem(duplicate, HttpStatusCode.Conflict, "account.cpf_already_registered");
    }

    [Fact]
    public async Task Open_GivenConcurrentOpeningsWithSameCpf_ThenOneIsCreatedAndOthersGet409()
    {
        var cpf = CpfGenerator.Next();

        var responses = await Task.WhenAll(Enumerable.Range(0, 5).Select(async _ =>
        {
            using var client = factory.CreateClient();
            return await client.PostAsJsonAsync(Accounts, new { holderName = "Maria da Silva", cpf }, Ct);
        }));

        responses.Count(r => r.StatusCode == HttpStatusCode.Created).Should().Be(1);
        foreach (var conflict in responses.Where(r => r.StatusCode != HttpStatusCode.Created))
        {
            await ShouldBeProblem(conflict, HttpStatusCode.Conflict, "account.cpf_already_registered");
        }
    }

    [Fact]
    public async Task Open_GivenInvalidCpf_ThenReturns400WithCode()
    {
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync(Accounts, new { holderName = "Maria da Silva", cpf = "111.111.111-11" }, Ct);

        await ShouldBeProblem(response, HttpStatusCode.BadRequest, "account.invalid_cpf");
    }

    [Fact]
    public async Task Open_GivenMissingField_ThenReturns400ValidationProblem()
    {
        using var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync(Accounts, new { holderName = "Maria da Silva" }, Ct);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        problem.GetProperty("errors").EnumerateObject().Select(e => e.Name)
            .Should().Contain(name => name.Equals("cpf", StringComparison.OrdinalIgnoreCase));
        problem.TryGetProperty("traceId", out _).Should().BeTrue();
    }

    [Fact]
    public async Task Open_GivenMalformedJson_ThenReturns400ValidationProblem()
    {
        using var client = factory.CreateClient();
        using var content = new StringContent("{ \"holderName\": ", Encoding.UTF8, "application/json");

        var response = await client.PostAsync(Accounts, content, Ct);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        problem.TryGetProperty("errors", out _).Should().BeTrue();
    }

    [Fact]
    public async Task Read_GivenUnknownId_ThenReturns404WithCode()
    {
        using var client = factory.CreateClient();

        var response = await client.GetAsync($"{Accounts}/{Guid.CreateVersion7()}", Ct);

        await ShouldBeProblem(response, HttpStatusCode.NotFound, "account.not_found");
    }

    private static async Task ShouldBeProblem(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        response.StatusCode.Should().Be(status);
        response.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        problem.GetProperty("code").GetString().Should().Be(code);
        problem.GetProperty("status").GetInt32().Should().Be((int)status);
        problem.GetProperty("traceId").GetString().Should().NotBeNullOrWhiteSpace();
    }

    private static string Mask(string cpf) => $"{cpf[..3]}.{cpf[3..6]}.{cpf[6..9]}-{cpf[9..]}";
}
