using KrtBank.Accounts.Application.Accounts;
using KrtBank.Accounts.Domain.Accounts;
using KrtBank.Accounts.Infrastructure.Caching;
using Microsoft.Extensions.DependencyInjection;

namespace KrtBank.Accounts.UnitTests.Infrastructure;

/// <summary>
/// The cache as the API registers it (<see cref="AccountCaching.AddAccountCache"/>), pointed at a Redis
/// nobody listens on: every L2 call fails, which is exactly the "Redis down" case. Reads fail open; evictions
/// fail loudly, because only Redis confirming them makes them safe to acknowledge.
/// </summary>
public sealed class AccountCacheTests : IAsyncDisposable
{
    private const string UnreachableRedis = "127.0.0.1:1,connectTimeout=200,connectRetry=0";

    private readonly ServiceProvider _services;
    private readonly AccountCache _cache;

    public AccountCacheTests()
    {
        _services = new ServiceCollection()
            .AddLogging()
            .AddAccountCache(UnreachableRedis)
            .BuildServiceProvider();
        _cache = _services.GetRequiredService<AccountCache>();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task GetOrLoad_GivenRedisDown_ThenLoadsFromDatabase()
    {
        var account = NewAccount();

        var read = await _cache.GetOrLoadAsync(account.Id, _ => Task.FromResult<AccountDetails?>(account), Ct);

        read.Should().Be(account);
    }

    [Fact]
    public async Task GetOrLoad_GivenConcurrentMissesOnSameAccount_ThenLoadsOnce()
    {
        var account = NewAccount();
        var loads = 0;

        async Task<AccountDetails?> SlowLoad(CancellationToken token)
        {
            Interlocked.Increment(ref loads);
            await Task.Delay(200, token);
            return account;
        }

        var reads = await Task.WhenAll(
            Enumerable.Range(0, 20).Select(_ => _cache.GetOrLoadAsync(account.Id, SlowLoad, Ct)));

        reads.Should().AllBeEquivalentTo(account);
        loads.Should().Be(1);
    }

    [Fact]
    public async Task GetOrLoad_GivenAccountNotFound_ThenLoadsAgainNextTime()
    {
        var id = Guid.CreateVersion7();
        var loads = 0;

        for (var i = 0; i < 2; i++)
        {
            await _cache.GetOrLoadAsync(id, _ =>
            {
                loads++;
                return Task.FromResult<AccountDetails?>(null);
            }, Ct);
        }

        loads.Should().Be(2);
    }

    [Fact]
    public async Task Remove_GivenRedisDown_ThenThrowsSoTheEvictionIsRetried()
    {
        var remove = () => _cache.RemoveAsync(Guid.CreateVersion7(), Ct).AsTask();

        (await remove.Should().ThrowAsync<Exception>())
            .Which.Should().Match<Exception>(e => AccountCacheInvalidationHandler.IsRedisUnavailable(e));
    }

    [Fact]
    public async Task EvictIfStale_GivenRedisDown_ThenThrowsSoTheRecheckIsRetried()
    {
        var account = NewAccount();
        await _cache.GetOrLoadAsync(account.Id, _ => Task.FromResult<AccountDetails?>(account), Ct);

        var evict = () => _cache.EvictIfStaleAsync(account.Id, account.Version, Ct).AsTask();

        (await evict.Should().ThrowAsync<Exception>())
            .Which.Should().Match<Exception>(e => AccountCacheInvalidationHandler.IsRedisUnavailable(e));
    }

    public ValueTask DisposeAsync() => _services.DisposeAsync();

    private static AccountDetails NewAccount() => new(
        Guid.CreateVersion7(), "Maria da Silva", "52998224725", AccountStatus.Active,
        DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, 1);
}
