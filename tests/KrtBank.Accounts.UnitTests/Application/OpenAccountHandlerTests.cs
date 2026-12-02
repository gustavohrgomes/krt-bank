using KrtBank.Accounts.Application;
using KrtBank.Accounts.Application.Accounts;
using AccountOpened = KrtBank.Accounts.Contracts.AccountOpened;
using KrtBank.Accounts.Domain;
using KrtBank.Accounts.Domain.Accounts;
using KrtBank.Accounts.Domain.Accounts.Events;
using NSubstitute;

namespace KrtBank.Accounts.UnitTests.Application;

public class OpenAccountHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);

    private readonly IAccountRepository _accounts = Substitute.For<IAccountRepository>();
    private readonly TimeProvider _clock = new FixedTimeProvider(Now);
    private CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Handle_GivenNewCpf_ThenAddsActiveAccountAndReturnsItsDetails()
    {
        var (details, _) = await OpenAccountHandler.Handle(new OpenAccount("Maria da Silva", "529.982.247-25"), _accounts, _clock, Ct);

        details.Should().BeEquivalentTo(new
        {
            HolderName = "Maria da Silva",
            Cpf = "52998224725",
            Status = AccountStatus.Active,
            CreatedAt = Now,
            UpdatedAt = Now,
            Version = 1,
        });
        _accounts.Received(1).Add(Arg.Is<Account>(a =>
            a.Id == details.Id
            && a.Cpf == Cpf.Create("52998224725")
            && a.DomainEvents.OfType<AccountOpenedDomainEvent>().Count() == 1));
    }

    [Fact]
    public async Task Handle_GivenNewCpf_ThenReturnsAccountOpenedToCascade()
    {
        var (details, events) = await OpenAccountHandler.Handle(new OpenAccount("Maria da Silva", "529.982.247-25"), _accounts, _clock, Ct);

        var opened = events.Should().ContainSingle().Which.Should().BeOfType<AccountOpened>().Subject;
        opened.AccountId.Should().Be(details.Id);
        opened.Cpf.Should().Be("52998224725");
        opened.AccountVersion.Should().Be(1);
        opened.OccurredAt.Should().Be(Now);
    }

    [Fact]
    public async Task Handle_GivenCpfAlreadyRegistered_ThenThrowsCpfAlreadyRegisteredAndAddsNothing()
    {
        _accounts.ExistsByCpfAsync(Cpf.Create("52998224725"), Arg.Any<CancellationToken>()).Returns(true);

        var act = () => OpenAccountHandler.Handle(new OpenAccount("Maria da Silva", "529.982.247-25"), _accounts, _clock, Ct);

        (await act.Should().ThrowAsync<UseCaseException>()).Which.Code.Should().Be("account.cpf_already_registered");
        _accounts.DidNotReceive().Add(Arg.Any<Account>());
    }

    [Fact]
    public async Task Handle_GivenInvalidCpf_ThenThrowsDomainExceptionAndAddsNothing()
    {
        var act = () => OpenAccountHandler.Handle(new OpenAccount("Maria da Silva", "123"), _accounts, _clock, Ct);

        (await act.Should().ThrowAsync<DomainException>()).Which.Code.Should().Be("account.invalid_cpf");
        _accounts.DidNotReceive().Add(Arg.Any<Account>());
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
