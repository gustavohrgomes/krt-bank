using System.Net;
using KrtBank.Accounts.IntegrationTests.Infrastructure;

namespace KrtBank.Accounts.IntegrationTests;

public class SmokeTests(KrtBankApiFactory factory)
{
    [Fact]
    public async Task Liveness_GivenApiRunningAgainstContainers_ThenReturnsOk()
    {
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/health/live", TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Readiness_GivenPostgresRabbitMqAndRedisUp_ThenReturnsHealthy()
    {
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/health/ready", TestContext.Current.CancellationToken);

        response.StatusCode.Should().Be(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken)).Should().Be("Healthy");
    }
}
