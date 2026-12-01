using System.Reflection;
using KrtBank.Accounts.Domain;
using KrtBank.Accounts.Domain.Accounts;
using KrtBank.Accounts.Domain.Accounts.Events;

namespace KrtBank.Accounts.UnitTests.Domain;

public class AccountTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);
    private static readonly HolderName Name = HolderName.Create("Maria da Silva");
    private static readonly Cpf Cpf = Cpf.Create("529.982.247-25");

    [Fact]
    public void Open_ThenAccountIsActiveWithVersionOneAndTimestamps()
    {
        var account = Account.Open(Name, Cpf, Now);

        account.HolderName.Should().Be(Name);
        account.Cpf.Should().Be(Cpf);
        account.Status.Should().Be(AccountStatus.Active);
        account.CreatedAt.Should().Be(Now);
        account.UpdatedAt.Should().Be(Now);
        account.Version.Should().Be(1);
    }

    [Fact]
    public void Open_GivenTimeWithSubMicrosecondTicks_ThenTimestampsAreTruncatedToMicroseconds()
    {
        var now = Now.AddTicks(1_234_567); // 123456.7 µs

        var account = Account.Open(Name, Cpf, now);

        account.CreatedAt.Should().Be(Now.AddTicks(1_234_560));
        account.UpdatedAt.Should().Be(Now.AddTicks(1_234_560));
    }

    [Fact]
    public void Open_ThenIdIsGuidVersion7()
    {
        var account = Account.Open(Name, Cpf, Now);

        account.Id.Should().NotBeEmpty();
        account.Id.Version.Should().Be(7);
    }

    [Fact]
    public void Open_ThenRegistersAccountOpenedDomainEvent()
    {
        var account = Account.Open(Name, Cpf, Now);

        account.DomainEvents.Should().ContainSingle()
            .Which.Should().Be(new AccountOpenedDomainEvent(account.Id, Now));
    }

    [Fact]
    public void ClearDomainEvents_GivenOpenedAccount_ThenNoEventsRemain()
    {
        var account = Account.Open(Name, Cpf, Now);

        account.ClearDomainEvents();

        account.DomainEvents.Should().BeEmpty();
    }

    [Fact]
    public void Remove_ThenMarksRemovedAtBumpsVersionAndRegistersAccountRemovedDomainEvent()
    {
        var account = Account.Open(Name, Cpf, Now);
        account.ClearDomainEvents();
        var later = Now.AddHours(1).AddTicks(7); // sub-microsecond ticks are dropped

        account.Remove(later);

        var expected = Now.AddHours(1);
        account.RemovedAt.Should().Be(expected);
        account.UpdatedAt.Should().Be(expected);
        account.Version.Should().Be(2);
        account.Status.Should().Be(AccountStatus.Active);
        account.DomainEvents.Should().ContainSingle()
            .Which.Should().Be(new AccountRemovedDomainEvent(account.Id, expected));
    }

    [Fact]
    public void Open_ThenAccountIsNotRemoved()
    {
        Account.Open(Name, Cpf, Now).RemovedAt.Should().BeNull();
    }

    [Fact]
    public void Remove_GivenRemovedAccount_ThenThrowsDomainException()
    {
        var account = Account.Open(Name, Cpf, Now);
        account.Remove(Now);
        account.ClearDomainEvents();

        var act = () => account.Remove(Now.AddHours(1));

        act.Should().Throw<DomainException>().Which.Code.Should().Be(AccountErrorCodes.AccountRemoved);
        account.Version.Should().Be(2);
        account.RemovedAt.Should().Be(Now);
        account.DomainEvents.Should().BeEmpty();
    }

    [Fact]
    public void Account_ThenHasNoPublicSetters()
    {
        var publicSetters = typeof(Account)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.SetMethod?.IsPublic == true)
            .Select(p => p.Name);

        publicSetters.Should().BeEmpty();
    }
}
