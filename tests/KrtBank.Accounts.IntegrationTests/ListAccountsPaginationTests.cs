using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using KrtBank.Accounts.IntegrationTests.Infrastructure;

namespace KrtBank.Accounts.IntegrationTests;

/// <summary>
/// Runs alone (no other test opens Accounts meanwhile), so the newest Accounts in the shared
/// database are exactly the ones opened here.
/// </summary>
[CollectionDefinition(DisableParallelization = true)]
public sealed class ListingCollection;

[Collection(typeof(ListingCollection))]
public class ListAccountsPaginationTests(KrtBankApiFactory factory)
{
    private const string Accounts = "/api/v1/accounts";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task List_GivenSeveralPages_ThenPagesAreNewestFirstWithoutGapsOrRepeats()
    {
        using var client = factory.CreateClient();
        var opened = new List<Guid>();
        for (var i = 0; i < 5; i++)
        {
            opened.Add(await Open(client, CpfGenerator.Next()));
        }

        var first = await ReadPage(client, $"{Accounts}?page=1&pageSize=2");
        var second = await ReadPage(client, $"{Accounts}?page=2&pageSize=2");
        var third = await ReadPage(client, $"{Accounts}?page=3&pageSize=2");

        first.GetProperty("page").GetInt32().Should().Be(1);
        first.GetProperty("pageSize").GetInt32().Should().Be(2);
        second.GetProperty("page").GetInt32().Should().Be(2);
        var totalCount = first.GetProperty("totalCount").GetInt32();
        totalCount.Should().BeGreaterThanOrEqualTo(5);
        second.GetProperty("totalCount").GetInt32().Should().Be(totalCount);

        var newestFirst = Ids(first).Concat(Ids(second)).Concat(Ids(third)).Take(5);
        newestFirst.Should().Equal(Enumerable.Reverse(opened));
    }

    [Fact]
    public async Task List_GivenPageBeyondTheLast_ThenReturnsNoItemsAndTheTotal()
    {
        using var client = factory.CreateClient();
        await Open(client, CpfGenerator.Next());

        var body = await ReadPage(client, $"{Accounts}?page=100000&pageSize=100");

        body.GetProperty("items").GetArrayLength().Should().Be(0);
        body.GetProperty("totalCount").GetInt32().Should().BeGreaterThanOrEqualTo(1);
    }

    [Theory]
    [InlineData(int.MaxValue, 20)]
    [InlineData(107374184, 20)] // (page - 1) * pageSize in int overflows to a negative offset
    [InlineData(42949674, 100)] // (page - 1) * pageSize in int wraps around to offset 4
    public async Task List_GivenPageWhoseOffsetExceedsInt_ThenReturnsNoItemsAndTheTotal(int page, int pageSize)
    {
        using var client = factory.CreateClient();
        // More Accounts than the wrapped offset (4), so a wrap would surface real Accounts.
        for (var i = 0; i < 5; i++)
        {
            await Open(client, CpfGenerator.Next());
        }

        var body = await ReadPage(client, $"{Accounts}?page={page}&pageSize={pageSize}");

        body.GetProperty("items").GetArrayLength().Should().Be(0);
        body.GetProperty("page").GetInt32().Should().Be(page);
        body.GetProperty("pageSize").GetInt32().Should().Be(pageSize);
        body.GetProperty("totalCount").GetInt32().Should().BeGreaterThanOrEqualTo(1);
    }

    private static IEnumerable<Guid> Ids(JsonElement page) =>
        page.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetGuid()).ToList();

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
}
