using KrtBank.ServiceDefaults;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace KrtBank.Accounts.UnitTests.ServiceDefaults;

public class HealthCheckRegistrationTests
{
    // Nothing listens on port 1: the connection is refused at once, like a stopped broker.
    private const string UnreachableRabbitMq = "amqp://guest:guest@127.0.0.1:1/";

    [Theory]
    [InlineData(HealthStatus.Degraded)]
    [InlineData(HealthStatus.Unhealthy)]
    public void AddServiceDefaults_GivenMessageBrokerFailureStatus_ThenRabbitMqCheckUsesIt(HealthStatus failureStatus)
    {
        using var host = BuildHost(failureStatus, AllDependencies());

        Registration(host, "rabbitmq").FailureStatus.Should().Be(failureStatus);
    }

    [Fact]
    public void AddServiceDefaults_GivenBrokerDegraded_ThenPostgresStaysUnhealthyAndRedisDegraded()
    {
        using var host = BuildHost(HealthStatus.Degraded, AllDependencies());

        Registration(host, "postgres").FailureStatus.Should().Be(HealthStatus.Unhealthy);
        Registration(host, "redis").FailureStatus.Should().Be(HealthStatus.Degraded);
        Registration(host, "rabbitmq").Tags.Should().BeEquivalentTo([ServiceDefaultsExtensions.ReadyTag]);
    }

    [Theory]
    [InlineData(HealthStatus.Degraded)]
    [InlineData(HealthStatus.Unhealthy)]
    public async Task Readiness_GivenBrokerUnreachable_ThenReportsConfiguredFailureStatus(HealthStatus failureStatus)
    {
        using var host = BuildHost(failureStatus, new() { ["ConnectionStrings:RabbitMq"] = UnreachableRabbitMq });
        var health = host.Services.GetRequiredService<HealthCheckService>();

        var report = await health.CheckHealthAsync(
            r => r.Tags.Contains(ServiceDefaultsExtensions.ReadyTag),
            TestContext.Current.CancellationToken);

        report.Status.Should().Be(failureStatus);
        report.Entries["rabbitmq"].Status.Should().Be(failureStatus);
    }

    private static Dictionary<string, string?> AllDependencies() => new()
    {
        ["ConnectionStrings:Postgres"] = "Host=localhost;Database=krtbank;Username=u;Password=p",
        ["ConnectionStrings:RabbitMq"] = UnreachableRabbitMq,
        ["ConnectionStrings:Redis"] = "localhost:6379",
    };

    private static IHost BuildHost(HealthStatus messageBrokerFailureStatus, Dictionary<string, string?> settings)
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { EnvironmentName = "Testing" });
        builder.Configuration.AddInMemoryCollection(settings);
        builder.AddServiceDefaults(messageBrokerFailureStatus);
        return builder.Build();
    }

    private static HealthCheckRegistration Registration(IHost host, string name) =>
        host.Services.GetRequiredService<IOptions<HealthCheckServiceOptions>>().Value.Registrations
            .Single(r => r.Name == name);
}
