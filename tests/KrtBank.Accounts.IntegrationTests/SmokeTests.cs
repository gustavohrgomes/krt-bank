using System.Net;
using KrtBank.Accounts.IntegrationTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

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

    [Fact]
    public void Readiness_GivenApiHost_ThenOnlyPostgresTakesTheReplicaOut()
    {
        var registrations = factory.Services.GetRequiredService<IOptions<HealthCheckServiceOptions>>().Value.Registrations
            .ToDictionary(r => r.Name, r => r.FailureStatus);

        // The outbox holds events while RabbitMQ is down and reads fall through to the database without Redis.
        registrations["rabbitmq"].Should().Be(HealthStatus.Degraded);
        registrations["redis"].Should().Be(HealthStatus.Degraded);
        registrations["postgres"].Should().Be(HealthStatus.Unhealthy);
    }
}
