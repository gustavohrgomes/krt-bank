using KrtBank.Accounts.Application.Accounts;
using KrtBank.Accounts.Contracts;
using KrtBank.Accounts.Infrastructure.Caching;
using Microsoft.Extensions.DependencyInjection;
using Wolverine;
using ZiggyCreatures.Caching.Fusion;
using DomainAccountStatus = KrtBank.Accounts.Domain.Accounts.AccountStatus;

namespace KrtBank.Accounts.UnitTests.Infrastructure;

/// <summary>
/// A cold read that loaded version N before the change committed can write N back after the eviction ran.
/// The handler therefore schedules a recheck that evicts any entry older than the event's version.
/// Here the cache is L1 only (no Redis), which isolates the eviction logic from Redis availability.
/// </summary>
public sealed class AccountCacheInvalidationHandlerTests : IDisposable
{
    private readonly FusionCache _fusionCache = new(new FusionCacheOptions());
    private readonly AccountCache _cache;

    public AccountCacheInvalidationHandlerTests() => _cache = new AccountCache(_fusionCache);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Handle_GivenAccountChanged_ThenSchedulesRecheckForEventVersion()
    {
        var changed = NewChanged(Guid.CreateVersion7(), 4);

        var recheck = await AccountCacheInvalidationHandler.Handle(changed, _cache, Ct);

        recheck.Message.Should().Be(new RecheckAccountCache(changed.AccountId, 4));
        recheck.Options!.ScheduleDelay.Should().BePositive();
    }

    [Fact]
    public async Task Handle_GivenAccountRemoved_ThenSchedulesRecheckForEventVersion()
    {
        var removed = new AccountRemoved(
            Guid.CreateVersion7(), DateTimeOffset.UtcNow, 3, DateTimeOffset.UtcNow, Guid.CreateVersion7(),
            "Maria da Silva", "52998224725", AccountStatus.Active, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow);

        var recheck = await AccountCacheInvalidationHandler.Handle(removed, _cache, Ct);

        recheck.Message.Should().Be(new RecheckAccountCache(removed.AccountId, 3));
        recheck.Options!.ScheduleDelay.Should().BePositive();
    }

    [Fact]
    public async Task Handle_GivenCachedAccountChanged_ThenNextReadLoadsAgain()
    {
        var (account, loads, load) = Counting();
        await _cache.GetOrLoadAsync(account.Id, load, Ct);
        await _cache.GetOrLoadAsync(account.Id, load, Ct);

        await AccountCacheInvalidationHandler.Handle(NewChanged(account.Id, 2), _cache, Ct);
        await _cache.GetOrLoadAsync(account.Id, load, Ct);

        loads().Should().Be(2);
    }

    [Fact]
    public async Task Recheck_GivenCachedVersionOlderThanEvent_ThenNextReadLoadsAgain()
    {
        var (account, loads, load) = Counting();
        await _cache.GetOrLoadAsync(account.Id, load, Ct);

        await AccountCacheInvalidationHandler.Handle(new RecheckAccountCache(account.Id, account.Version + 1), _cache, Ct);
        await _cache.GetOrLoadAsync(account.Id, load, Ct);

        loads().Should().Be(2);
    }

    [Fact]
    public async Task Recheck_GivenCachedVersionAtLeastEventVersion_ThenKeepsEntry()
    {
        var (account, loads, load) = Counting();
        await _cache.GetOrLoadAsync(account.Id, load, Ct);

        await AccountCacheInvalidationHandler.Handle(new RecheckAccountCache(account.Id, account.Version), _cache, Ct);
        await _cache.GetOrLoadAsync(account.Id, load, Ct);

        loads().Should().Be(1);
    }

    [Fact]
    public async Task Handle_GivenRedisDown_ThenFailsWithAnErrorTheRetryPolicyRetries()
    {
        await using var services = new ServiceCollection()
            .AddLogging()
            .AddAccountCache("127.0.0.1:1,connectTimeout=200,connectRetry=0")
            .BuildServiceProvider();
        var cache = services.GetRequiredService<AccountCache>();
        var accountId = Guid.CreateVersion7();

        var evict = () => AccountCacheInvalidationHandler.Handle(NewChanged(accountId, 2), cache, Ct);
        var recheck = () => AccountCacheInvalidationHandler.Handle(new RecheckAccountCache(accountId, 2), cache, Ct).AsTask();

        (await evict.Should().ThrowAsync<Exception>())
            .Which.Should().Match<Exception>(e => AccountCacheInvalidationHandler.IsRedisUnavailable(e));
        (await recheck.Should().ThrowAsync<Exception>())
            .Which.Should().Match<Exception>(e => AccountCacheInvalidationHandler.IsRedisUnavailable(e));
    }

    [Fact]
    public void RetryPolicy_GivenRedisOutage_ThenKeepsRetryingDurablyInsteadOfDeadLettering()
    {
        AccountCacheInvalidationHandler.IsRedisUnavailable(new FusionCacheDistributedCacheException("down")).Should().BeTrue();
        AccountCacheInvalidationHandler.IsRedisUnavailable(new FusionCacheBackplaneException("down")).Should().BeTrue();
        AccountCacheInvalidationHandler.IsRedisUnavailable(new InvalidOperationException()).Should().BeFalse();
        AccountCacheInvalidationHandler.RedisOutageRetryDelays.Should().NotBeEmpty()
            .And.BeInAscendingOrder()
            .And.OnlyContain(delay => delay <= TimeSpan.FromMinutes(1), "a stale copy outlives the outage by at most the last delay");
    }

    public void Dispose() => _fusionCache.Dispose();

    private static AccountChanged NewChanged(Guid accountId, int version) => new(
        Guid.CreateVersion7(), DateTimeOffset.UtcNow, version, AccountChange.Deactivated, accountId,
        "Maria da Silva", "52998224725", AccountStatus.Inactive, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow);

    private static (AccountDetails Account, Func<int> Loads, Func<CancellationToken, Task<AccountDetails?>> Load) Counting()
    {
        var account = new AccountDetails(
            Guid.CreateVersion7(), "Maria da Silva", "52998224725", DomainAccountStatus.Active,
            DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, 1);
        var loads = 0;
        return (account, () => loads, _ =>
        {
            loads++;
            return Task.FromResult<AccountDetails?>(account);
        });
    }
}
