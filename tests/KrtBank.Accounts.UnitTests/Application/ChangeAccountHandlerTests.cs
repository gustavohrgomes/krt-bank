using KrtBank.Accounts.Application;
using KrtBank.Accounts.Application.Accounts;
using KrtBank.Accounts.Contracts;
using KrtBank.Accounts.Domain;
using KrtBank.Accounts.Domain.Accounts;
using NSubstitute;
using AccountStatus = KrtBank.Accounts.Domain.Accounts.AccountStatus;

namespace KrtBank.Accounts.UnitTests.Application;

public class ChangeAccountHandlerTests
{
    private static readonly DateTimeOffset OpenedAt = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Now = OpenedAt.AddHours(1);

    private readonly IAccountRepository _accounts = Substitute.For<IAccountRepository>();
    private readonly TimeProvider _clock = new FixedTimeProvider(Now);
    private readonly Account _account;

    public ChangeAccountHandlerTests()
    {
        _account = Account.Open(HolderName.Create("Maria da Silva"), Cpf.Create("529.982.247-25"), OpenedAt);
        _account.ClearDomainEvents();
        _accounts.GetByIdAsync(_account.Id, Arg.Any<CancellationToken>()).Returns(_account);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ChangeHolderName_GivenNewName_ThenReturnsNewVersionAndAccountChangedToCascade()
    {
        var (details, events) = await ChangeHolderNameHandler.Handle(
            new ChangeHolderName(_account.Id, "Maria Souza"), _accounts, _clock, Ct);

        details.Should().BeEquivalentTo(new { HolderName = "Maria Souza", Version = 2, UpdatedAt = Now });
        var changed = events.Should().ContainSingle().Which.Should().BeOfType<AccountChanged>().Subject;
        changed.Change.Should().Be(AccountChange.HolderNameChanged);
        changed.AccountVersion.Should().Be(2);
    }

    [Fact]
    public async Task ChangeHolderName_GivenSameName_ThenReturnsCurrentVersionAndNoEvents()
    {
        var (details, events) = await ChangeHolderNameHandler.Handle(
            new ChangeHolderName(_account.Id, "Maria da Silva"), _accounts, _clock, Ct);

        details.Version.Should().Be(1);
        events.Should().BeEmpty();
    }

    [Fact]
    public async Task ChangeHolderName_GivenInvalidName_ThenThrowsDomainException()
    {
        var act = () => ChangeHolderNameHandler.Handle(new ChangeHolderName(_account.Id, "1"), _accounts, _clock, Ct);

        (await act.Should().ThrowAsync<DomainException>()).Which.Code.Should().Be("account.invalid_holder_name");
    }

    [Fact]
    public async Task Deactivate_GivenActiveAccount_ThenReturnsNewVersionAndAccountChangedToCascade()
    {
        var (details, events) = await DeactivateAccountHandler.Handle(
            new DeactivateAccount(_account.Id), _accounts, _clock, Ct);

        details.Should().BeEquivalentTo(new { Status = AccountStatus.Inactive, Version = 2 });
        events.Should().ContainSingle().Which.Should().BeOfType<AccountChanged>()
            .Which.Change.Should().Be(AccountChange.Deactivated);
    }

    [Fact]
    public async Task Activate_GivenInactiveAccount_ThenReturnsNewVersionAndAccountChangedToCascade()
    {
        _account.Deactivate(OpenedAt);
        _account.ClearDomainEvents();

        var (details, events) = await ActivateAccountHandler.Handle(
            new ActivateAccount(_account.Id), _accounts, _clock, Ct);

        details.Should().BeEquivalentTo(new { Status = AccountStatus.Active, Version = 3 });
        events.Should().ContainSingle().Which.Should().BeOfType<AccountChanged>()
            .Which.Change.Should().Be(AccountChange.Activated);
    }

    [Fact]
    public async Task Activate_GivenActiveAccount_ThenReturnsCurrentVersionAndNoEvents()
    {
        var (details, events) = await ActivateAccountHandler.Handle(
            new ActivateAccount(_account.Id), _accounts, _clock, Ct);

        details.Version.Should().Be(1);
        events.Should().BeEmpty();
    }

    [Fact]
    public async Task Deactivate_GivenUnknownAccount_ThenThrowsNotFound()
    {
        var act = () => DeactivateAccountHandler.Handle(new DeactivateAccount(Guid.CreateVersion7()), _accounts, _clock, Ct);

        (await act.Should().ThrowAsync<UseCaseException>()).Which.Code.Should().Be("account.not_found");
    }

    [Fact]
    public async Task ChangeHolderName_GivenMatchingExpectedVersion_ThenChanges()
    {
        var (details, _) = await ChangeHolderNameHandler.Handle(
            new ChangeHolderName(_account.Id, "Maria Souza", ExpectedVersion: 1), _accounts, _clock, Ct);

        details.Version.Should().Be(2);
    }

    [Fact]
    public async Task ChangeHolderName_GivenDivergentExpectedVersion_ThenThrowsPreconditionFailedAndChangesNothing()
    {
        var act = () => ChangeHolderNameHandler.Handle(
            new ChangeHolderName(_account.Id, "Maria Souza", ExpectedVersion: 7), _accounts, _clock, Ct);

        (await act.Should().ThrowAsync<UseCaseException>()).Which.Code.Should().Be("account.precondition_failed");
        _account.HolderName.Value.Should().Be("Maria da Silva");
        _account.DomainEvents.Should().BeEmpty();
    }

    [Fact]
    public async Task Activate_GivenDivergentExpectedVersion_ThenThrowsPreconditionFailedEvenIfNothingWouldChange()
    {
        var act = () => ActivateAccountHandler.Handle(new ActivateAccount(_account.Id, ExpectedVersion: 2), _accounts, _clock, Ct);

        (await act.Should().ThrowAsync<UseCaseException>()).Which.Code.Should().Be("account.precondition_failed");
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
