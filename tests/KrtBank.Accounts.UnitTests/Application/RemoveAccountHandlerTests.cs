using KrtBank.Accounts.Application;
using KrtBank.Accounts.Application.Accounts;
using KrtBank.Accounts.Domain.Accounts;
using NSubstitute;
using AccountRemoved = KrtBank.Accounts.Contracts.AccountRemoved;

namespace KrtBank.Accounts.UnitTests.Application;

public class RemoveAccountHandlerTests
{
    private static readonly DateTimeOffset OpenedAt = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Now = OpenedAt.AddHours(3);

    private readonly IAccountRepository _accounts = Substitute.For<IAccountRepository>();
    private readonly TimeProvider _clock = new FixedTimeProvider(Now);
    private CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Handle_GivenLiveAccount_ThenRemovesItAndReturnsAccountRemovedToCascade()
    {
        var account = Account.Open(HolderName.Create("Maria da Silva"), Cpf.Create("529.982.247-25"), OpenedAt);
        account.ClearDomainEvents();
        _accounts.GetByIdAsync(account.Id, Arg.Any<CancellationToken>()).Returns(account);

        var events = await RemoveAccountHandler.Handle(new RemoveAccount(account.Id), _accounts, _clock, Ct);

        account.RemovedAt.Should().Be(Now);
        var removed = events.Should().ContainSingle().Which.Should().BeOfType<AccountRemoved>().Subject;
        removed.AccountId.Should().Be(account.Id);
        removed.RemovedAt.Should().Be(Now);
        removed.AccountVersion.Should().Be(2);
    }

    [Fact]
    public async Task Handle_GivenUnknownOrRemovedAccount_ThenThrowsNotFound()
    {
        // The repository never returns a Removed Account, so both cases look the same here.
        var accountId = Guid.CreateVersion7();
        _accounts.GetByIdAsync(accountId, Arg.Any<CancellationToken>()).Returns((Account?)null);

        var act = () => RemoveAccountHandler.Handle(new RemoveAccount(accountId), _accounts, _clock, Ct);

        (await act.Should().ThrowAsync<UseCaseException>()).Which.Code.Should().Be("account.not_found");
    }

    [Fact]
    public async Task Handle_GivenDivergentExpectedVersion_ThenThrowsPreconditionFailedAndRemovesNothing()
    {
        var account = Account.Open(HolderName.Create("Maria da Silva"), Cpf.Create("529.982.247-25"), OpenedAt);
        account.ClearDomainEvents();
        _accounts.GetByIdAsync(account.Id, Arg.Any<CancellationToken>()).Returns(account);

        var act = () => RemoveAccountHandler.Handle(new RemoveAccount(account.Id, ExpectedVersion: 7), _accounts, _clock, Ct);

        (await act.Should().ThrowAsync<UseCaseException>()).Which.Code.Should().Be("account.precondition_failed");
        account.RemovedAt.Should().BeNull();
        account.DomainEvents.Should().BeEmpty();
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
