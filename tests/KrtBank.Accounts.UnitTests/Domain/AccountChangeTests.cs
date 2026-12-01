using KrtBank.Accounts.Domain;
using KrtBank.Accounts.Domain.Accounts;
using KrtBank.Accounts.Domain.Accounts.Events;

namespace KrtBank.Accounts.UnitTests.Domain;

public class AccountChangeTests
{
    private static readonly DateTimeOffset OpenedAt = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Later = OpenedAt.AddHours(1);

    [Fact]
    public void ChangeHolderName_GivenDifferentName_ThenRenamesBumpsVersionAndRegistersEvent()
    {
        var account = OpenedAccount();

        account.ChangeHolderName(HolderName.Create("Maria Souza"), Later);

        account.HolderName.Should().Be(HolderName.Create("Maria Souza"));
        account.UpdatedAt.Should().Be(Later);
        account.CreatedAt.Should().Be(OpenedAt);
        account.Version.Should().Be(2);
        account.DomainEvents.Should().ContainSingle()
            .Which.Should().Be(new AccountHolderNameChangedDomainEvent(account.Id, Later));
    }

    [Fact]
    public void ChangeHolderName_GivenSameName_ThenChangesNothing()
    {
        var account = OpenedAccount();

        account.ChangeHolderName(HolderName.Create("  Maria   da Silva "), Later);

        ShouldBeUnchanged(account);
    }

    [Fact]
    public void Deactivate_GivenActiveAccount_ThenBecomesInactiveBumpsVersionAndRegistersEvent()
    {
        var account = OpenedAccount();

        account.Deactivate(Later);

        account.Status.Should().Be(AccountStatus.Inactive);
        account.UpdatedAt.Should().Be(Later);
        account.Version.Should().Be(2);
        account.DomainEvents.Should().ContainSingle()
            .Which.Should().Be(new AccountDeactivatedDomainEvent(account.Id, Later));
    }

    [Fact]
    public void Deactivate_GivenInactiveAccount_ThenChangesNothing()
    {
        var account = OpenedAccount();
        account.Deactivate(OpenedAt);
        account.ClearDomainEvents();

        account.Deactivate(Later);

        account.Status.Should().Be(AccountStatus.Inactive);
        account.Version.Should().Be(2);
        account.UpdatedAt.Should().Be(OpenedAt);
        account.DomainEvents.Should().BeEmpty();
    }

    [Fact]
    public void Activate_GivenInactiveAccount_ThenBecomesActiveBumpsVersionAndRegistersEvent()
    {
        var account = OpenedAccount();
        account.Deactivate(OpenedAt);
        account.ClearDomainEvents();

        account.Activate(Later);

        account.Status.Should().Be(AccountStatus.Active);
        account.UpdatedAt.Should().Be(Later);
        account.Version.Should().Be(3);
        account.DomainEvents.Should().ContainSingle()
            .Which.Should().Be(new AccountActivatedDomainEvent(account.Id, Later));
    }

    [Fact]
    public void Activate_GivenActiveAccount_ThenChangesNothing()
    {
        var account = OpenedAccount();

        account.Activate(Later);

        ShouldBeUnchanged(account);
    }

    [Fact]
    public void ChangeHolderName_GivenTimeWithSubMicrosecondTicks_ThenUpdatedAtIsTruncatedToMicroseconds()
    {
        var account = OpenedAccount();

        account.ChangeHolderName(HolderName.Create("Maria Souza"), Later.AddTicks(1_234_567));

        account.UpdatedAt.Should().Be(Later.AddTicks(1_234_560));
    }

    [Fact]
    public void ChangeHolderName_GivenRemovedAccount_ThenThrowsDomainException()
    {
        var account = RemovedAccount();

        var act = () => account.ChangeHolderName(HolderName.Create("Maria Souza"), Later);

        act.Should().Throw<DomainException>().Which.Code.Should().Be(AccountErrorCodes.AccountRemoved);
        account.HolderName.Should().Be(HolderName.Create("Maria da Silva"));
    }

    [Fact]
    public void Activate_GivenRemovedAccount_ThenThrowsDomainException()
    {
        var account = RemovedAccount();

        var act = () => account.Activate(Later);

        act.Should().Throw<DomainException>().Which.Code.Should().Be(AccountErrorCodes.AccountRemoved);
    }

    [Fact]
    public void Deactivate_GivenRemovedAccount_ThenThrowsDomainException()
    {
        var account = RemovedAccount();

        var act = () => account.Deactivate(Later);

        act.Should().Throw<DomainException>().Which.Code.Should().Be(AccountErrorCodes.AccountRemoved);
        account.Status.Should().Be(AccountStatus.Active);
    }

    private static Account RemovedAccount()
    {
        var account = OpenedAccount();
        account.Remove(OpenedAt);
        account.ClearDomainEvents();
        return account;
    }

    private static Account OpenedAccount()
    {
        var account = Account.Open(HolderName.Create("Maria da Silva"), Cpf.Create("529.982.247-25"), OpenedAt);
        account.ClearDomainEvents();
        return account;
    }

    private static void ShouldBeUnchanged(Account account)
    {
        account.HolderName.Should().Be(HolderName.Create("Maria da Silva"));
        account.Status.Should().Be(AccountStatus.Active);
        account.Version.Should().Be(1);
        account.UpdatedAt.Should().Be(OpenedAt);
        account.DomainEvents.Should().BeEmpty();
    }
}
