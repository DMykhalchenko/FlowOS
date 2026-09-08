// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;

namespace FlowOS.Web.Account;

/// <summary>
/// #5408/DEC-126 — what the account-key phone change carries between its two steps
/// (<c>/account/change-phone-number</c> and its <c>/confirm</c>). Sealed and cookie-carried for the same
/// reason <see cref="PendingRegistration"/> is: the number the code went to must never be read back from
/// the query string, or step two would trust a caller-chosen phone instead of the one the password check
/// actually gated.
///
/// **This is also the mechanism that closes the re-authentication gap DEC-126 ruling 3 requires.** The
/// confirm step does not ask for the password a second time — it trusts this cookie instead, and that is
/// only safe because the cookie is minted at send-time, AFTER the password check there has already
/// passed. Without it, an attacker who separately obtains a valid <c>{phone, code}</c> pair (e.g. by
/// driving the send step for a number they themselves own) could reach confirm on a merely-hijacked
/// session and move the victim's key with no password knowledge at all — exactly the takeover
/// <see cref="AccountEndpoints"/>'s change-email re-authentication comment describes, applied here.
/// <see cref="ActorId"/> is checked against the confirming session's own id so a leftover cookie on a
/// shared browser cannot be replayed by a second person who happens to sign in afterward.
/// </summary>
internal sealed record PendingAccountKeyPhoneChange(Guid ActorId, string PhoneKey)
{
    private const string Purpose = "FlowOS.Account.PendingAccountKeyPhoneChange";

    public static string Protect(IDataProtectionProvider provider, PendingAccountKeyPhoneChange pending) =>
        provider.CreateProtector(Purpose).Protect(JsonSerializer.Serialize(pending));

    /// Returns null for anything that is not a payload this server sealed — tampering, a stale blob from
    /// before a key rotation, or an expired/absent cookie. The caller starts the change over rather than
    /// trying to salvage it.
    public static PendingAccountKeyPhoneChange? Unprotect(IDataProtectionProvider provider, string? sealedPayload)
    {
        if (string.IsNullOrWhiteSpace(sealedPayload))
            return null;

        try
        {
            return JsonSerializer.Deserialize<PendingAccountKeyPhoneChange>(
                provider.CreateProtector(Purpose).Unprotect(sealedPayload));
        }
        catch (Exception e) when (e is System.Security.Cryptography.CryptographicException or JsonException)
        {
            return null;
        }
    }
}
