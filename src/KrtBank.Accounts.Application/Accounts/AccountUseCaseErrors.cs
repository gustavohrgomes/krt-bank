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

    public const string PreconditionFailedCode = "account.precondition_failed";
    public const string ConcurrencyConflictCode = "account.concurrency_conflict";

    public static UseCaseException PreconditionFailed(Guid accountId, int expectedVersion, int currentVersion) =>
        new(PreconditionFailedCode,
            $"Account '{accountId}' is at version {currentVersion}, not the expected {expectedVersion}.");

    public static UseCaseException ConcurrencyConflict() =>
        new(ConcurrencyConflictCode, "The Account was changed concurrently. Read it again and retry.");
}
