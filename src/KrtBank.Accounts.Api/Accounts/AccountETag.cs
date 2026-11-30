using Microsoft.Net.Http.Headers;

namespace KrtBank.Accounts.Api.Accounts;

/// <summary>The Account <c>Version</c> as a strong entity tag: <c>"{version}"</c>.</summary>
public static class AccountETag
{
    public static string From(int version) => new EntityTagHeaderValue($"\"{version}\"").ToString();
}
