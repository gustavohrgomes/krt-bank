using KrtBank.Accounts.Application.Accounts;
using KrtBank.Accounts.Contracts;
using KrtBank.Accounts.Domain.Accounts;
using ContractStatus = KrtBank.Accounts.Contracts.AccountStatus;

namespace KrtBank.Accounts.UnitTests.Application;

public class AccountIntegrationEventMapperTests
{
    private static readonly DateTimeOffset OpenedAt = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Map_GivenOpenedAccount_ThenReturnsAccountOpenedWithSnapshotAndMetadata()
    {
        var account = Account.Open(HolderName.Create("Maria da Silva"), Cpf.Create("529.982.247-25"), OpenedAt);

        var events = AccountIntegrationEventMapper.Map(account);

        var opened = events.Should().ContainSingle().Which.Should().BeOfType<AccountOpened>().Subject;
        opened.Should().BeEquivalentTo(new
        {
            AccountId = account.Id,
            HolderName = "Maria da Silva",
            Cpf = "52998224725",
            Status = ContractStatus.Active,
            CreatedAt = OpenedAt,
            UpdatedAt = OpenedAt,
            OccurredAt = OpenedAt,
            AccountVersion = 1,
        });
        opened.EventId.Version.Should().Be(7);
        opened.OccurredAt.Offset.Should().Be(TimeSpan.Zero);
    }

    [Fact]
    public void Map_GivenRemovedAccount_ThenReturnsAccountRemovedWithRemovedAtSnapshotAndMetadata()
    {
        var removedAt = OpenedAt.AddHours(2);
        var account = Account.Open(HolderName.Create("Maria da Silva"), Cpf.Create("529.982.247-25"), OpenedAt);
        account.ClearDomainEvents();
        account.Remove(removedAt);

        var events = AccountIntegrationEventMapper.Map(account);

        var removed = events.Should().ContainSingle().Which.Should().BeOfType<AccountRemoved>().Subject;
        removed.Should().BeEquivalentTo(new
        {
            AccountId = account.Id,
            HolderName = "Maria da Silva",
            Cpf = "52998224725",
            Status = ContractStatus.Active,
            CreatedAt = OpenedAt,
            UpdatedAt = removedAt,
            RemovedAt = removedAt,
            OccurredAt = removedAt,
            AccountVersion = 2,
        });
        removed.EventId.Version.Should().Be(7);
    }

    [Fact]
    public void Map_GivenAccountWithoutPendingDomainEvents_ThenReturnsNothing()
    {
        var account = Account.Open(HolderName.Create("Maria da Silva"), Cpf.Create("529.982.247-25"), OpenedAt);
        account.ClearDomainEvents();

        AccountIntegrationEventMapper.Map(account).Should().BeEmpty();
    }

    [Fact]
    public void Map_GivenRenamedAccount_ThenReturnsAccountChangedWithHolderNameChanged()
    {
        var changedAt = OpenedAt.AddHours(1);
        var account = Account.Open(HolderName.Create("Maria da Silva"), Cpf.Create("529.982.247-25"), OpenedAt);
        account.ClearDomainEvents();

        account.ChangeHolderName(HolderName.Create("Maria Souza"), changedAt);
        var events = AccountIntegrationEventMapper.Map(account);

        var changed = events.Should().ContainSingle().Which.Should().BeOfType<AccountChanged>().Subject;
        changed.Should().BeEquivalentTo(new
        {
            Change = AccountChange.HolderNameChanged,
            AccountId = account.Id,
            HolderName = "Maria Souza",
            Cpf = "52998224725",
            Status = ContractStatus.Active,
            CreatedAt = OpenedAt,
            UpdatedAt = changedAt,
            OccurredAt = changedAt,
            AccountVersion = 2,
        });
        changed.EventId.Version.Should().Be(7);
    }

    [Fact]
    public void Map_GivenDeactivatedAccount_ThenReturnsAccountChangedWithDeactivated()
    {
        var account = Account.Open(HolderName.Create("Maria da Silva"), Cpf.Create("529.982.247-25"), OpenedAt);
        account.ClearDomainEvents();

        account.Deactivate(OpenedAt.AddHours(1));
        var events = AccountIntegrationEventMapper.Map(account);

        var changed = events.Should().ContainSingle().Which.Should().BeOfType<AccountChanged>().Subject;
        changed.Change.Should().Be(AccountChange.Deactivated);
        changed.Status.Should().Be(ContractStatus.Inactive);
        changed.AccountVersion.Should().Be(2);
    }

    [Fact]
    public void Map_GivenReactivatedAccount_ThenReturnsAccountChangedWithActivated()
    {
        var account = Account.Open(HolderName.Create("Maria da Silva"), Cpf.Create("529.982.247-25"), OpenedAt);
        account.Deactivate(OpenedAt.AddHours(1));
        account.ClearDomainEvents();

        account.Activate(OpenedAt.AddHours(2));
        var events = AccountIntegrationEventMapper.Map(account);

        var changed = events.Should().ContainSingle().Which.Should().BeOfType<AccountChanged>().Subject;
        changed.Change.Should().Be(AccountChange.Activated);
        changed.Status.Should().Be(ContractStatus.Active);
        changed.AccountVersion.Should().Be(3);
    }
}
