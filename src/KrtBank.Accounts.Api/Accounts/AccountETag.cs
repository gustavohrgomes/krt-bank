using Microsoft.Net.Http.Headers;

namespace KrtBank.Accounts.Api.Accounts;

/// <summary>The Account <c>Version</c> as a strong entity tag: <c>"{version}"</c>.</summary>
public static class AccountETag
{
    public static string From(int version) => new EntityTagHeaderValue($"\"{version}\"").ToString();

    /// <summary>
    /// The version a request's <c>If-Match</c> expects: null when the header is absent or <c>*</c> (any version).
    /// A tag that is not one Account version (malformed, or a list of several) yields <see cref="NoVersion"/>,
    /// which never matches, so the precondition fails with 412.
    /// </summary>
    public static int? ExpectedVersion(IList<EntityTagHeaderValue> ifMatch)
    {
        if (ifMatch.Count == 0 || ifMatch.Any(tag => tag.Equals(EntityTagHeaderValue.Any)))
        {
            return null;
        }

        return ifMatch.Count == 1 && int.TryParse(ifMatch[0].Tag.AsSpan().Trim('"'), out var version)
            ? version
            : NoVersion;
    }

    /// <summary>Versions start at 1, so 0 is never the current one.</summary>
    private const int NoVersion = 0;
}
