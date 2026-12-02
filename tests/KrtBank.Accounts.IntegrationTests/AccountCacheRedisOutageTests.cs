using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Text.Json;
using KrtBank.Accounts.Application.Accounts;
using KrtBank.Accounts.Contracts;
using KrtBank.Accounts.Infrastructure.Caching;
using KrtBank.Accounts.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using StackExchange.Redis;
using Testcontainers.Redis;
using DomainAccountStatus = KrtBank.Accounts.Domain.Accounts.AccountStatus;

namespace KrtBank.Accounts.IntegrationTests;

/// <summary>
/// Redis goes away while an Account is cached, the Account changes, and the API restarts before Redis is back.
/// FusionCache's own auto-recovery of the eviction lives in memory and dies with the process, so only the durable
/// queue can still remove the stale copy. Each test owns its Redis and leaves the shared one alone. The outage is a
/// stop and start of the container on a fixed host port: Redis saves its data on shutdown, so the stale copy comes
/// back with it. (A paused container would not do: the commands sent while paused still run on unpause.)
/// </summary>
public sealed class AccountCacheRedisOutageTests(KrtBankApiFactory factory) : IAsyncLifetime
{
    private const string Accounts = "/api/v1/accounts";

    private readonly RedisContainer _redis = new RedisBuilder("redis:8-alpine")
        .WithPortBinding(FreeTcpPort(), RedisBuilder.RedisPort)
        .Build();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private string RedisConnectionString => $"{_redis.GetConnectionString()},connectTimeout=1000";

    public async ValueTask InitializeAsync() => await _redis.StartAsync();

    public async ValueTask DisposeAsync() => await _redis.DisposeAsync();

    [Fact]
    public async Task Eviction_GivenRedisDown_ThenFailsUntilRedisIsBackAndThenRemovesTheStaleCopy()
    {
        var account = NewAccount(version: 1);
        var key = AccountCache.KeyFor(account.Id);
        var changed = NewChanged(account.Id, version: 2);

        await using (var beforeRestart = CacheServices())
        {
            var cache = beforeRestart.GetRequiredService<AccountCache>();
            await WaitForRedisAsync(cache);
            await cache.GetOrLoadAsync(account.Id, _ => Task.FromResult<AccountDetails?>(account), Ct);
            (await KeyExistsAsync(key)).Should().BeTrue();

            await _redis.StopAsync(Ct);

            var evict = () => AccountCacheInvalidationHandler.Handle(changed, cache, Ct);
            var recheck = () => AccountCacheInvalidationHandler
                .Handle(new RecheckAccountCache(account.Id, 2), cache, Ct).AsTask();
            (await evict.Should().ThrowAsync<Exception>())
                .Which.Should().Match<Exception>(e => AccountCacheInvalidationHandler.IsRedisUnavailable(e));
            (await recheck.Should().ThrowAsync<Exception>())
                .Which.Should().Match<Exception>(e => AccountCacheInvalidationHandler.IsRedisUnavailable(e));
        }

        await _redis.StartAsync(Ct);
        (await KeyExistsAsync(key)).Should().BeTrue("the outage and the restart left the stale copy in Redis");

        // The retry, delivered from the durable inbox to the restarted process.
        await using var afterRestart = CacheServices();
        var restartedCache = afterRestart.GetRequiredService<AccountCache>();
        await AccountCacheInvalidationHandler.Handle(changed, restartedCache, Ct);

        (await KeyExistsAsync(key)).Should().BeFalse();
    }

    [Fact]
    public async Task Recheck_GivenStaleCopyOnlyInRedis_ThenRemovesItEvenIfMemoryIsUpToDate()
    {
        var stale = NewAccount(version: 1);
        var current = stale with { HolderName = "Maria Souza", Version = 2 };

        await using (var otherInstance = CacheServices())
        {
            var otherCache = otherInstance.GetRequiredService<AccountCache>();
            await WaitForRedisAsync(otherCache);
            await otherCache.GetOrLoadAsync(stale.Id, _ => Task.FromResult<AccountDetails?>(stale), Ct);
        }

        await using (var services = CacheServices())
        {
            var cache = services.GetRequiredService<AccountCache>();
            await WaitForRedisAsync(cache);
            await _redis.StopAsync(Ct);

            // Redis down: this instance reads version 2 from the database and keeps it only in L1.
            await cache.GetOrLoadAsync(stale.Id, _ => Task.FromResult<AccountDetails?>(current), Ct);

            await _redis.StartAsync(Ct);
            await WaitForRedisAsync(cache);
            await AccountCacheInvalidationHandler.Handle(new RecheckAccountCache(stale.Id, 2), cache, Ct);
        }

        // After a restart, nothing in memory: the next read goes to L2 and must not find version 1 there.
        await using var restarted = CacheServices();
        var read = await restarted.GetRequiredService<AccountCache>()
            .GetOrLoadAsync(stale.Id, _ => Task.FromResult<AccountDetails?>(current), Ct);
        read!.Version.Should().Be(2);
    }

    /// <summary>
    /// The bug end to end: cached v1, Redis down, rename (v2), API restart, Redis back with v1. The restarted
    /// API must end up serving v2 once the durable retry gets through.
    /// </summary>
    [Fact]
    public async Task Read_GivenChangeDuringRedisOutageAndRestart_ThenEventuallyServesTheChangedAccount()
    {
        var postgres = await CreateDatabaseAsync();
        Guid id;

        await using (var beforeRestart = Api(postgres))
        {
            using var client = beforeRestart.CreateClient();
            await WaitForRedisAsync(beforeRestart.Services.GetRequiredService<AccountCache>());
            id = await OpenAsync(client);
            (await ReadAsync(client, id)).HolderName.Should().Be("Maria da Silva");
            (await KeyExistsAsync(AccountCache.KeyFor(id))).Should().BeTrue();

            await _redis.StopAsync(Ct);
            (await client.PutAsJsonAsync($"{Accounts}/{id}", new { holderName = "Maria Souza" }, Ct))
                .StatusCode.Should().Be(HttpStatusCode.NoContent);

            // Long enough for the eviction and its 5s recheck to have run (and, before the fix, to be acknowledged).
            await Task.Delay(TimeSpan.FromSeconds(10), Ct);
        }

        await _redis.StartAsync(Ct);
        (await KeyExistsAsync(AccountCache.KeyFor(id))).Should().BeTrue("the outage left version 1 in Redis");

        await using var afterRestart = Api(postgres);
        using var restartedClient = afterRestart.CreateClient();
        // Read through Redis, not around it: with L2 unreachable the read would fall open to the database.
        await WaitForRedisAsync(afterRestart.Services.GetRequiredService<AccountCache>());
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(120);
        (string? HolderName, string? ETag) read;
        do
        {
            read = await ReadAsync(restartedClient, id);
            if (read.HolderName == "Maria Souza")
            {
                break;
            }

            await Task.Delay(TimeSpan.FromSeconds(1), Ct);
        }
        while (DateTime.UtcNow < deadline);

        read.HolderName.Should().Be("Maria Souza", "the durable retry must evict version 1 from Redis");
        read.ETag.Should().Be("\"2\"");
    }

    /// <summary>
    /// The Redis client connects in the background and fails fast until then, so the first L2 write of a fresh
    /// instance can be skipped (fail-open). A strict eviction succeeds only once the connection is up.
    /// </summary>
    private static async Task WaitForRedisAsync(AccountCache cache)
    {
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                await cache.RemoveAsync(Guid.CreateVersion7(), Ct);
                return;
            }
            catch (Exception e) when (AccountCacheInvalidationHandler.IsRedisUnavailable(e) && attempt < 300)
            {
                await Task.Delay(100, Ct);
            }
        }
    }

    private static int FreeTcpPort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    private ServiceProvider CacheServices() =>
        new ServiceCollection().AddLogging().AddAccountCache(RedisConnectionString).BuildServiceProvider();

    /// <summary>The API on its own database and this test's Redis, so no other host drains its durable inbox.</summary>
    private WebApplicationFactory<Program> Api(string postgres) =>
        factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("ConnectionStrings:Postgres", postgres);
            builder.UseSetting("ConnectionStrings:Redis", RedisConnectionString);
        });

    private async Task<string> CreateDatabaseAsync()
    {
        var database = $"krtbank_outage_{Guid.NewGuid():N}";
        await using (var connection = new NpgsqlConnection(factory.PostgresConnectionString))
        {
            await connection.OpenAsync(Ct);
            await using var command = new NpgsqlCommand($"CREATE DATABASE {database}", connection);
            await command.ExecuteNonQueryAsync(Ct);
        }

        return new NpgsqlConnectionStringBuilder(factory.PostgresConnectionString) { Database = database }
            .ConnectionString;
    }

    /// <summary>FusionCache prefixes L2 keys with its wire-format version (<c>v2:</c>), hence the pattern.</summary>
    private async Task<bool> KeyExistsAsync(string key)
    {
        await using var redis = await ConnectionMultiplexer.ConnectAsync(_redis.GetConnectionString());
        var server = redis.GetServer(redis.GetEndPoints()[0]);
        await foreach (var _ in server.KeysAsync(pattern: $"*{key}"))
        {
            return true;
        }

        return false;
    }

    private static async Task<(string? HolderName, string? ETag)> ReadAsync(HttpClient client, Guid id)
    {
        var response = await client.GetAsync($"{Accounts}/{id}", Ct);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
        return (body.GetProperty("holderName").GetString(), response.Headers.ETag?.Tag);
    }

    private static async Task<Guid> OpenAsync(HttpClient client)
    {
        var response = await client.PostAsJsonAsync(
            Accounts, new { holderName = "Maria da Silva", cpf = CpfGenerator.Next() }, Ct);
        response.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("id").GetGuid();
    }

    private static AccountDetails NewAccount(int version) => new(
        Guid.CreateVersion7(), "Maria da Silva", "52998224725", DomainAccountStatus.Active,
        DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, version);

    private static AccountChanged NewChanged(Guid accountId, int version) => new(
        Guid.CreateVersion7(), DateTimeOffset.UtcNow, version, AccountChange.HolderNameChanged, accountId,
        "Maria Souza", "52998224725", AccountStatus.Active, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow);
}
