using System.Reflection;
using KrtBank.Accounts.Application;
using KrtBank.Accounts.Application.Accounts;
using KrtBank.Accounts.Domain.Accounts;
using Wolverine.Attributes;

namespace KrtBank.Accounts.UnitTests.Architecture;

/// <summary>
/// <c>AutoApplyTransactions</c> wraps every handler that reaches the DbContext in a transaction. Queries opt out
/// with <c>[NonTransactional]</c> (a cache hit must not need the database); commands must never opt out, or
/// their changes and outbox messages would not be saved.
/// </summary>
public class HandlerTransactionConventionTests
{
    private static readonly Type[] Handlers = typeof(ApplicationAssembly).Assembly.GetTypes()
        .Where(type => type.IsPublic && type.Name.EndsWith("Handler", StringComparison.Ordinal))
        .ToArray();

    [Fact]
    public void Handlers_GivenApplication_ThenSomeAreFound() =>
        Handlers.Should().Contain([typeof(GetAccountHandler), typeof(ListAccountsHandler), typeof(OpenAccountHandler)]);

    [Fact]
    public void Handler_GivenQuery_ThenIsNonTransactional()
    {
        var queriesWithTransaction = Handlers
            .Where(handler => Uses<IAccountQueries>(handler) && !Uses<IAccountRepository>(handler))
            .Where(handler => !IsNonTransactional(handler))
            .Select(handler => handler.Name);

        queriesWithTransaction.Should().BeEmpty("a read handler opens no transaction; mark it [NonTransactional]");
    }

    [Fact]
    public void Handler_GivenCommand_ThenIsNotNonTransactional()
    {
        var commandsWithoutTransaction = Handlers
            .Where(handler => Uses<IAccountRepository>(handler) && IsNonTransactional(handler))
            .Select(handler => handler.Name);

        commandsWithoutTransaction.Should().BeEmpty("a command must keep the transaction that saves it and its outbox");
    }

    private static bool Uses<T>(Type handler) =>
        HandleMethods(handler).Any(method => method.GetParameters().Any(p => p.ParameterType == typeof(T)));

    private static bool IsNonTransactional(Type handler) =>
        handler.IsDefined(typeof(NonTransactionalAttribute))
        || HandleMethods(handler).Any(method => method.IsDefined(typeof(NonTransactionalAttribute)));

    private static IEnumerable<MethodInfo> HandleMethods(Type handler) =>
        handler.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.Instance)
            .Where(method => method.Name is "Handle" or "HandleAsync");
}
