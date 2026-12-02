namespace KrtBank.Accounts.Domain.Accounts;

/// <summary>Stable codes of the domain rules of an Account.</summary>
public static class AccountErrorCodes
{
    public const string InvalidCpf = "account.invalid_cpf";
    public const string InvalidHolderName = "account.invalid_holder_name";

    /// <summary>Any operation on a Removed Account. The API hides it as <c>account.not_found</c>.</summary>
    public const string AccountRemoved = "account.removed";
}
