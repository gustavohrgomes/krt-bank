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
    public void TryProcess_GivenFirstEventForAccount_ThenRunsHandler()
    {
        var handled = 0;

        _store.TryProcess(FraudPrevention, Opened(), () => handled++).Should().BeTrue();

        handled.Should().Be(1);
    }

    [Fact]
    public void TryProcess_GivenRedeliveredEvent_ThenDiscardsDuplicate()
    {
        var opened = Opened();
        Process(opened);
        var handled = 0;

        _store.TryProcess(FraudPrevention, opened, () => handled++).Should().BeFalse();

        handled.Should().Be(0);
    }

    [Fact]
    public void TryProcess_GivenHandlerThrew_ThenRetryOfSameEventRunsHandler()
    {
        var opened = Opened();
        var failing = () => _store.TryProcess(FraudPrevention, opened, () => throw new InvalidOperationException("boom"));
        failing.Should().Throw<InvalidOperationException>();
        var handled = 0;

        _store.TryProcess(FraudPrevention, opened, () => handled++).Should().BeTrue();

        handled.Should().Be(1);
    }

    [Fact]
    public void TryProcess_GivenHandlerThrewOnNewerVersion_ThenOlderVersionIsStillAccepted()
    {
        Process(Changed(accountVersion: 2));
        var failing = () => _store.TryProcess(FraudPrevention, Changed(accountVersion: 4),
            () => throw new InvalidOperationException("boom"));
        failing.Should().Throw<InvalidOperationException>();

        _store.TryProcess(FraudPrevention, Changed(accountVersion: 3), () => { }).Should().BeTrue();
    }

    [Fact]
    public void TryProcess_GivenSameEventInAnotherArea_ThenRunsHandler()
    {
        var opened = Opened();
        Process(opened);

        _store.TryProcess("cards", opened, () => { }).Should().BeTrue();
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    public void TryProcess_GivenVersionNotNewerThanLastSeen_ThenDiscardsStaleEvent(int staleVersion)
    {
        Process(Changed(accountVersion: 3));
        var handled = 0;

        _store.TryProcess(FraudPrevention, Changed(staleVersion), () => handled++).Should().BeFalse();

        handled.Should().Be(0);
    }

    [Fact]
    public void TryProcess_GivenNewerVersion_ThenRunsHandler()
    {
        Process(Opened());
        Process(Changed(accountVersion: 2));

        _store.TryProcess(FraudPrevention, Changed(accountVersion: 3), () => { }).Should().BeTrue();
    }

    [Fact]
    public void TryProcess_GivenOpenedArrivesAfterChange_ThenStillRunsHandler()
    {
        // Each event type has its own queue: the opening can be delivered after a quick rename.
        Process(Changed(accountVersion: 2));
        var handled = 0;

        _store.TryProcess(FraudPrevention, Opened(), () => handled++).Should().BeTrue();

        handled.Should().Be(1);
    }

    [Fact]
    public void TryProcess_GivenLateOpened_ThenOlderChangeIsStillStale()
    {
        Process(Changed(accountVersion: 3));
        Process(Opened());

        _store.TryProcess(FraudPrevention, Changed(accountVersion: 2), () => { }).Should().BeFalse();
    }

    [Fact]
    public void TryProcess_GivenRedeliveredLateOpened_ThenDiscardsDuplicate()
    {
        var opened = Opened();
        Process(Changed(accountVersion: 2));
        Process(opened);
        var handled = 0;

        _store.TryProcess(FraudPrevention, opened, () => handled++).Should().BeFalse();

        handled.Should().Be(0);
    }

    [Fact]
    public void TryProcess_GivenOlderVersionOfAnotherAccount_ThenRunsHandler()
    {
        Process(Changed(accountVersion: 3));

        _store.TryProcess(FraudPrevention, Opened() with { AccountId = Guid.CreateVersion7() }, () => { })
            .Should().BeTrue();
    }

    private void Process(IAccountEvent accountEvent) => _store.TryProcess(FraudPrevention, accountEvent, () => { });

    private static AccountChanged Changed(int accountVersion) => new(
        Guid.CreateVersion7(), DateTimeOffset.UtcNow, accountVersion, AccountChange.HolderNameChanged, AccountId,
        "Maria Souza", "52998224725", AccountStatus.Active, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow);

    private static AccountOpened Opened() => new(
        Guid.CreateVersion7(), DateTimeOffset.UtcNow, 1, AccountId,
        "Maria da Silva", "52998224725", AccountStatus.Active, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow);
}
