using KrtBank.Accounts.Contracts;
using KrtBank.Consumers.Sample.Idempotency;
using Microsoft.Extensions.Logging.Abstractions;

namespace KrtBank.Accounts.UnitTests.Consumers;

public class InMemoryProcessedEventStoreTests
{
    private const string FraudPrevention = "fraud-prevention";
    private static readonly Guid AccountId = Guid.CreateVersion7();

    private readonly InMemoryProcessedEventStore _store = new(NullLogger<InMemoryProcessedEventStore>.Instance);

    [Fact]
    public void TryAccept_GivenFirstEventForAccount_ThenAccepts()
    {
        _store.TryAccept(FraudPrevention, Opened()).Should().BeTrue();
    }

    [Fact]
    public void TryAccept_GivenRedeliveredEvent_ThenDiscardsDuplicate()
    {
        var opened = Opened();
        _store.TryAccept(FraudPrevention, opened);

        _store.TryAccept(FraudPrevention, opened).Should().BeFalse();
    }

    [Fact]
    public void TryAccept_GivenSameEventInAnotherArea_ThenAccepts()
    {
        var opened = Opened();
        _store.TryAccept(FraudPrevention, opened);

        _store.TryAccept("cards", opened).Should().BeTrue();
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void TryAccept_GivenVersionNotNewerThanLastSeen_ThenDiscardsStaleEvent(int staleVersion)
    {
        _store.TryAccept(FraudPrevention, Changed(accountVersion: 3));

        _store.TryAccept(FraudPrevention, Changed(staleVersion)).Should().BeFalse();
    }

    [Fact]
    public void TryAccept_GivenNewerVersion_ThenAccepts()
    {
        _store.TryAccept(FraudPrevention, Opened());
        _store.TryAccept(FraudPrevention, Changed(accountVersion: 2));

        _store.TryAccept(FraudPrevention, Changed(accountVersion: 3)).Should().BeTrue();
    }

    [Fact]
    public void TryAccept_GivenOlderVersionOfAnotherAccount_ThenAccepts()
    {
        _store.TryAccept(FraudPrevention, Changed(accountVersion: 3));

        _store.TryAccept(FraudPrevention, Opened() with { AccountId = Guid.CreateVersion7() }).Should().BeTrue();
    }

    private static AccountChanged Changed(int accountVersion) => new(
        Guid.CreateVersion7(), DateTimeOffset.UtcNow, accountVersion, AccountChange.HolderNameChanged, AccountId,
        "Maria Souza", "52998224725", AccountStatus.Active, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow);

    private static AccountOpened Opened() => new(
        Guid.CreateVersion7(), DateTimeOffset.UtcNow, 1, AccountId,
        "Maria da Silva", "52998224725", AccountStatus.Active, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow);
}
