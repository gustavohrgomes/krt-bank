using KrtBank.Accounts.Contracts;
using KrtBank.Accounts.Domain.Accounts;

namespace KrtBank.Accounts.Application.Accounts;

/// <summary>
/// Renames the Holder. The CPF cannot be changed. <paramref name="ExpectedVersion"/> comes from
/// <c>If-Match</c>; null means "any version".
/// </summary>
public sealed record ChangeHolderName(Guid AccountId, string HolderName, int? ExpectedVersion = null);

/// <summary>Activates an Account. See <see cref="ChangeHolderName"/> for <paramref name="ExpectedVersion"/>.</summary>
public sealed record ActivateAccount(Guid AccountId, int? ExpectedVersion = null);

/// <summary>Deactivates an Account. See <see cref="ChangeHolderName"/> for <paramref name="ExpectedVersion"/>.</summary>
public sealed record DeactivateAccount(Guid AccountId, int? ExpectedVersion = null);

/// <remarks>
/// Every Change handler returns the Account as it stands (its <c>Version</c> is the new <c>ETag</c>)
/// and the integration events to cascade. A no-op returns no events, so nothing is published.
/// A concurrent writer is caught by the <c>Version</c> concurrency token on commit
/// (<c>account.concurrency_conflict</c>, translated by Infrastructure).
/// </remarks>
public static class ChangeHolderNameHandler
{
    public static async Task<(AccountDetails Details, IReadOnlyList<IAccountEvent> Events)> Handle(
        ChangeHolderName command,
        IAccountRepository accounts,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        var holderName = Domain.Accounts.HolderName.Create(command.HolderName);
        var account = await accounts.GetExistingAtVersionAsync(command.AccountId, command.ExpectedVersion, cancellationToken);

        account.ChangeHolderName(holderName, clock.GetUtcNow());

        return AccountCommandResult.DetailsAndEvents(account);
    }
}

public static class ActivateAccountHandler
{
    public static async Task<(AccountDetails Details, IReadOnlyList<IAccountEvent> Events)> Handle(
        ActivateAccount command,
        IAccountRepository accounts,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        var account = await accounts.GetExistingAtVersionAsync(command.AccountId, command.ExpectedVersion, cancellationToken);

        account.Activate(clock.GetUtcNow());

        return AccountCommandResult.DetailsAndEvents(account);
    }
}

public static class DeactivateAccountHandler
{
    public static async Task<(AccountDetails Details, IReadOnlyList<IAccountEvent> Events)> Handle(
        DeactivateAccount command,
        IAccountRepository accounts,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        var account = await accounts.GetExistingAtVersionAsync(command.AccountId, command.ExpectedVersion, cancellationToken);

        account.Deactivate(clock.GetUtcNow());

        return AccountCommandResult.DetailsAndEvents(account);
    }
}
