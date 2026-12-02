namespace KrtBank.Accounts.Application;

/// <summary>
/// A use case refused by the Application layer (not a domain invariant), such as an Account
/// that does not exist. <see cref="Code"/> is stable and part of the HTTP contract.
/// </summary>
public sealed class UseCaseException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}
