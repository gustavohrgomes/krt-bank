using System.Collections.Concurrent;
using KrtBank.Accounts.Application.Accounts;
using KrtBank.Accounts.Domain.Accounts;
using KrtBank.Accounts.Infrastructure.Caching;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace KrtBank.Accounts.UnitTests.Infrastructure;

/// <summary>
/// The cache as the API registers it (<see cref="AccountCaching.AddAccountCache"/>), pointed at a Redis
/// nobody listens on: every L2 call fails, which is exactly the "Redis down" case.
/// </summary>
public sealed class AccountCacheTests : IAsyncDisposable
{
    private const string UnreachableRedis = "127.0.0.1:1,connectTimeout=200,connectRetry=0";

    private readonly CapturingLoggerProvider _logs = new();
    private readonly ServiceProvider _services;
    private readonly AccountCache _cache;

    public AccountCacheTests()
    {
        _services = new ServiceCollection()
            .AddLogging(logging => logging.AddProvider(_logs))
            .AddAccountCache(UnreachableRedis)
            .BuildServiceProvider();
        _cache = _services.GetRequiredService<AccountCache>();
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task GetOrLoad_GivenRedisDown_ThenLoadsFromDatabaseAndLogsWarning()
    {
        var account = NewAccount();

        var read = await _cache.GetOrLoadAsync(account.Id, _ => Task.FromResult<AccountDetails?>(account), Ct);

        read.Should().Be(account);
        _logs.Entries.Should().Contain(e => e.Level == LogLevel.Warning && e.Category.StartsWith("ZiggyCreatures"));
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
    public async Task Remove_GivenCachedAccount_ThenNextReadLoadsAgain()
    {
        var account = NewAccount();
        var loads = 0;
        Task<AccountDetails?> Load(CancellationToken _)
        {
            loads++;
            return Task.FromResult<AccountDetails?>(account);
        }

        await _cache.GetOrLoadAsync(account.Id, Load, Ct);
        await _cache.GetOrLoadAsync(account.Id, Load, Ct);
        await _cache.RemoveAsync(account.Id, Ct);
        await _cache.GetOrLoadAsync(account.Id, Load, Ct);

        loads.Should().Be(2);
    }

    [Fact]
    public async Task EvictIfStale_GivenCachedVersionOlderThanEvent_ThenNextReadLoadsAgain()
    {
        var account = NewAccount();
        var loads = 0;
        Task<AccountDetails?> Load(CancellationToken _)
        {
            loads++;
            return Task.FromResult<AccountDetails?>(account);
        }

        await _cache.GetOrLoadAsync(account.Id, Load, Ct);
        await _cache.EvictIfStaleAsync(account.Id, account.Version + 1, Ct);
        await _cache.GetOrLoadAsync(account.Id, Load, Ct);

        loads.Should().Be(2);
    }

    [Fact]
    public async Task EvictIfStale_GivenCachedVersionAtLeastEventVersion_ThenKeepsEntry()
    {
        var account = NewAccount();
        var loads = 0;
        Task<AccountDetails?> Load(CancellationToken _)
        {
            loads++;
            return Task.FromResult<AccountDetails?>(account);
        }

        await _cache.GetOrLoadAsync(account.Id, Load, Ct);
        await _cache.EvictIfStaleAsync(account.Id, account.Version, Ct);
        await _cache.GetOrLoadAsync(account.Id, Load, Ct);

        loads.Should().Be(1);
    }

    public ValueTask DisposeAsync() => _services.DisposeAsync();

    private static AccountDetails NewAccount() => new(
        Guid.CreateVersion7(), "Maria da Silva", "52998224725", AccountStatus.Active,
        DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, 1);

    private sealed class CapturingLoggerProvider : ILoggerProvider
    {
        public ConcurrentQueue<(string Category, LogLevel Level)> Entries { get; } = new();

        public ILogger CreateLogger(string categoryName) => new Logger(categoryName, Entries);

        public void Dispose()
        {
        }

        private sealed class Logger(string category, ConcurrentQueue<(string, LogLevel)> entries) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(
                LogLevel logLevel, EventId eventId, TState state, Exception? exception,
                Func<TState, Exception?, string> formatter) =>
                entries.Enqueue((category, logLevel));
        }
    }
}
