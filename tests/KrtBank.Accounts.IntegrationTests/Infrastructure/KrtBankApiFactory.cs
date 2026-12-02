using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Testcontainers.PostgreSql;
using Testcontainers.RabbitMq;
using Testcontainers.Redis;

namespace KrtBank.Accounts.IntegrationTests.Infrastructure;

/// <summary>
/// Boots the real API against throwaway PostgreSQL, RabbitMQ and Redis containers.
/// Shared by every test in the assembly (see <see cref="AssemblyFixture"/>), so the
/// containers start once per test run.
/// </summary>
public class KrtBankApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    private readonly PostgreSqlContainer _postgres = new PostgreSqlBuilder("postgres:17-alpine")
        .WithDatabase("krtbank")
        .WithUsername("krtbank")
        .WithPassword("krtbank")
        .Build();

    private readonly RabbitMqContainer _rabbitMq = new RabbitMqBuilder("rabbitmq:4-management-alpine")
        .WithUsername("krtbank")
        .WithPassword("krtbank")
        .Build();

    private readonly RedisContainer _redis = new RedisBuilder("redis:8-alpine")
        .Build();

    private readonly Lock _clientsGate = new();

    /// <summary>For tests that take a dependency down under the running API (see <c>OutageApiFactory</c>).</summary>
    protected Task StopRabbitMqContainerAsync(CancellationToken ct) => _rabbitMq.StopAsync(ct);

    /// <inheritdoc cref="StopRabbitMqContainerAsync"/>
    protected Task StopPostgresContainerAsync(CancellationToken ct) => _postgres.StopAsync(ct);

    /// <summary>For tests that bind their own queue to an exchange, as a consumer would.</summary>
    public string RabbitMqConnectionString => _rabbitMq.GetConnectionString();

    /// <summary>For tests that play a concurrent writer straight against the database.</summary>
    public string PostgresConnectionString => _postgres.GetConnectionString();

    public async ValueTask InitializeAsync()
    {
        await Task.WhenAll(
            _postgres.StartAsync(),
            _rabbitMq.StartAsync(),
            _redis.StartAsync());

        // Boot the host once, here. Lazily, parallel tests' first CreateClient() calls race and
        // build several hosts, whose concurrent startup migrations collide (42701/42P07).
        StartServer();
    }

    /// <summary>
    /// Thread-safe <see cref="WebApplicationFactory{TEntryPoint}.CreateClient()"/>. The base class records every
    /// client in a plain <c>List&lt;HttpClient&gt;</c>; parallel tests adding to it at once could leave a null slot,
    /// which <see cref="DisposeAsync"/> then dereferences (the intermittent NullReferenceException at teardown).
    /// </summary>
    public new HttpClient CreateClient()
    {
        lock (_clientsGate)
        {
            return base.CreateClient();
        }
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Postgres", _postgres.GetConnectionString());
        builder.UseSetting("ConnectionStrings:RabbitMq", _rabbitMq.GetConnectionString());
        builder.UseSetting("ConnectionStrings:Redis", _redis.GetConnectionString());
        builder.UseSetting("Database:ApplyMigrationsOnStartup", "true");
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        await Task.WhenAll(
            _postgres.DisposeAsync().AsTask(),
            _rabbitMq.DisposeAsync().AsTask(),
            _redis.DisposeAsync().AsTask());
    }
}
