using KrtBank.Accounts.Contracts;
using KrtBank.Accounts.Infrastructure.Caching;
using Wolverine;
using ZiggyCreatures.Caching.Fusion;

namespace KrtBank.Accounts.UnitTests.Infrastructure;

/// <summary>
/// A cold read that loaded version N before the change committed can write N back after the eviction ran.
/// The handler therefore schedules a recheck that evicts any entry older than the event's version.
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
        var changed = new AccountChanged(
            Guid.CreateVersion7(), DateTimeOffset.UtcNow, 4, AccountChange.Deactivated, Guid.CreateVersion7(),
            "Maria da Silva", "52998224725", AccountStatus.Inactive, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow);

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

    public void Dispose() => _fusionCache.Dispose();
}
