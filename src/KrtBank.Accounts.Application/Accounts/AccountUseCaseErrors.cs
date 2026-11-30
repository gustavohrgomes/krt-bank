namespace KrtBank.Accounts.Application.Accounts;

/// <summary>Stable codes, and the matching exceptions, of the Account use cases.</summary>
public static class AccountUseCaseErrors
{
    public const string NotFoundCode = "account.not_found";
    public const string CpfAlreadyRegisteredCode = "account.cpf_already_registered";

    public static UseCaseException NotFound(Guid accountId) =>
        new(NotFoundCode, $"Account '{accountId}' was not found.");

    // Same message whether the CPF belongs to a live or a Removed Account: never reveal which.
    public static UseCaseException CpfAlreadyRegistered() =>
        new(CpfAlreadyRegisteredCode, "The CPF is already registered.");
}
