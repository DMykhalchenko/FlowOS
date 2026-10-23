// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;

namespace FlowOS.Web.Account;

/// <summary>
/// #8379/DEC-378 — what an e-mail change by an account with no password carries between its two steps
/// (<c>/account/change-email</c> and its <c>/confirm</c>). Sealed and cookie-carried like
/// <see cref="PendingAccountKeyPhoneChange"/>: the address the code was sent for must never be read back from the form of step two,
/// or a caller could redeem a code sent for one address and write another. <see cref="ActorId"/> is checked against the confirming
/// session so a leftover cookie on a shared browser cannot be replayed by the next person to sign in.
/// </summary>
internal sealed record PendingAccountEmailChange(Guid ActorId, string Email)
{
    private const string Purpose = "FlowOS.Account.PendingAccountEmailChange";

    public static string Protect(IDataProtectionProvider provider, PendingAccountEmailChange pending) =>
        provider.CreateProtector(Purpose).Protect(JsonSerializer.Serialize(pending));

    /// Null for anything this server did not seal — tampering, a stale blob from before a key rotation, an absent cookie.
    public static PendingAccountEmailChange? Unprotect(IDataProtectionProvider provider, string? sealedPayload)
    {
        if (string.IsNullOrWhiteSpace(sealedPayload))
            return null;

        try
        {
            return JsonSerializer.Deserialize<PendingAccountEmailChange>(
                provider.CreateProtector(Purpose).Unprotect(sealedPayload));
        }
        catch (Exception e) when (e is System.Security.Cryptography.CryptographicException or JsonException)
        {
            return null;
        }
    }
}
