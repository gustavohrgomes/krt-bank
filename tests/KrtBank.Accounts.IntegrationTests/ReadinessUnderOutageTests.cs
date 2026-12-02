using System.Net;
using KrtBank.Accounts.IntegrationTests.Infrastructure;

namespace KrtBank.Accounts.IntegrationTests;

/// <summary>
/// Stops dependencies under a running API, so it gets its own containers and host (<see cref="OutageApiFactory"/>)
/// instead of the shared <see cref="KrtBankApiFactory"/>. Steps run in order inside one test: the broker first,
/// then the database.
/// </summary>
public class ReadinessUnderOutageTests(OutageApiFactory factory) : IClassFixture<OutageApiFactory>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Readiness_GivenBrokerDown_ThenDegradedWithOk_AndGivenDatabaseDownToo_ThenServiceUnavailable()
    {
        using var client = factory.CreateClient();
        (await client.GetAsync("/health/ready", Ct)).StatusCode.Should().Be(HttpStatusCode.OK);

        await factory.StopRabbitMqAsync(Ct);

        var brokerDown = await client.GetAsync("/health/ready", Ct);
        brokerDown.StatusCode.Should().Be(HttpStatusCode.OK, "events wait in the outbox, so the replica keeps serving");
        (await brokerDown.Content.ReadAsStringAsync(Ct)).Should().Be("Degraded");

        await factory.StopPostgresAsync(Ct);

        var databaseDown = await client.GetAsync("/health/ready", Ct);
        databaseDown.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        (await databaseDown.Content.ReadAsStringAsync(Ct)).Should().Be("Unhealthy");
    }
}
