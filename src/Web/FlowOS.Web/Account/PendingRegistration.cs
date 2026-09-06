// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;

namespace FlowOS.Web.Account;

/// <summary>
/// #5236 — what a half-finished registration carries between its two phases.
///
/// The email door became two-phase because a typed number must be PROVEN before it becomes the account
/// key (DEC-117's corrected invariant, sharpened by DEC-120, which made that same number the recovery
/// path). So the account is created in phase two, after the code, and everything phase one collected has
/// to survive the round trip.
///
/// **It is carried encrypted, and that is the point of this type existing at all.** The obvious two
/// alternatives are both wrong here: a query string puts a PASSWORD in the URL, browser history and
/// every log that records a request line; a plain hidden field puts it in the rendered page source. This
/// is sealed with <see cref="IDataProtector"/> and the ciphertext is what the form carries — the browser
/// holds an opaque blob it cannot read and cannot usefully tamper with, and the server is the only thing
/// that ever sees the password again.
/// </summary>
internal sealed record PendingRegistration(
    string FullName,
    string Email,
    string Password,
    string PhoneKey,
    string? InviteToken)
{
    /// The protector purpose. A purpose is a KEY, not a label — a payload sealed under one purpose
    /// cannot be opened under another, so this string is load-bearing and must not be "tidied".
    /// Namespaced the way every other protector in this codebase is (`FlowOS.<Area>.<Thing>`).
    private const string Purpose = "FlowOS.Account.PendingRegistration";

    public static string Protect(IDataProtectionProvider provider, PendingRegistration pending) =>
        provider.CreateProtector(Purpose).Protect(JsonSerializer.Serialize(pending));

    /// Returns null for anything that is not a payload this server sealed — tampering, a stale blob from
    /// before a key rotation, or an empty field. The caller sends the person back to phase one rather
    /// than trying to salvage it: there is nothing here that a partially-trusted value could safely fill.
    public static PendingRegistration? Unprotect(IDataProtectionProvider provider, string? sealedPayload)
    {
        if (string.IsNullOrWhiteSpace(sealedPayload))
            return null;

        try
        {
            return JsonSerializer.Deserialize<PendingRegistration>(
                provider.CreateProtector(Purpose).Unprotect(sealedPayload));
        }
        catch (Exception e) when (e is System.Security.Cryptography.CryptographicException or JsonException)
        {
            return null;
        }
    }
}
