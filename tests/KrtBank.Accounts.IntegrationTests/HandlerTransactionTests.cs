using KrtBank.Accounts.Application.Accounts;
using KrtBank.Accounts.IntegrationTests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Wolverine.Runtime;

namespace KrtBank.Accounts.IntegrationTests;

/// <summary>
/// Which handlers Wolverine wraps in the EF Core transaction (and so in the outbox). Commands must be;
/// queries must not, or a read served from the cache still needs the database to BEGIN/COMMIT.
/// </summary>
public class HandlerTransactionTests(KrtBankApiFactory factory)
{
    public static TheoryData<Type> Commands =>
    [
        typeof(OpenAccount),
        typeof(ChangeHolderName),
        typeof(ActivateAccount),
        typeof(DeactivateAccount),
        typeof(RemoveAccount),
    ];

    public static TheoryData<Type> Queries => [typeof(GetAccount), typeof(ListAccounts)];

    [Theory]
    [MemberData(nameof(Commands))]
    public void Handler_GivenCommand_ThenRunsInTransaction(Type command) =>
        IsTransactional(command).Should().BeTrue();

    [Theory]
    [MemberData(nameof(Queries))]
    public void Handler_GivenQuery_ThenRunsWithoutTransaction(Type query) =>
        IsTransactional(query).Should().BeFalse();

    private bool IsTransactional(Type messageType)
    {
        var runtime = (WolverineRuntime)factory.Services.GetRequiredService<IWolverineRuntime>();
        var chain = runtime.Handlers.ChainFor(messageType);
        chain.Should().NotBeNull($"{messageType.Name} has a handler");
        return chain!.IsTransactional;
    }
}
