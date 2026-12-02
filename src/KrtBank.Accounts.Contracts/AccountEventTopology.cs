namespace KrtBank.Accounts.Contracts;

/// <summary>
/// The wire identity of each Account event: its logical message name (decoupled from the CLR type name)
/// and the fanout exchange it is published to. Producer and consumers read the same table, so both sides agree.
/// </summary>
public static class AccountEventTopology
{
    public const string AccountOpenedExchange = "krtbank.accounts.account-opened.v1";
    public const string AccountChangedExchange = "krtbank.accounts.account-changed.v1";
    public const string AccountRemovedExchange = "krtbank.accounts.account-removed.v1";

    public static IReadOnlyList<AccountEventRoute> Routes { get; } =
    [
        new(typeof(AccountOpened), "account-opened.v1", AccountOpenedExchange),
        new(typeof(AccountChanged), "account-changed.v1", AccountChangedExchange),
        new(typeof(AccountRemoved), "account-removed.v1", AccountRemovedExchange),
    ];
}

/// <param name="EventType">The contract record.</param>
/// <param name="MessageName">Logical message identity on the wire (for example <c>account-opened.v1</c>).</param>
/// <param name="Exchange">Fanout exchange consumers bind their own queues to.</param>
public sealed record AccountEventRoute(Type EventType, string MessageName, string Exchange);
