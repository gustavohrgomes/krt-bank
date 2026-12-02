namespace KrtBank.Accounts.Domain;

/// <summary>
/// A broken domain rule. <see cref="Code"/> is stable and part of the HTTP contract
/// (it travels in the ProblemDetails <c>code</c> field).
/// </summary>
public sealed class DomainException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}
