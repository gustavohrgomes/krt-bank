namespace KrtBank.Accounts.Contracts;

/// <summary>Which kind of Change an <see cref="AccountChanged"/> event reports (serialized as a string).</summary>
public enum AccountChange
{
    HolderNameChanged,
    Activated,
    Deactivated,
}
