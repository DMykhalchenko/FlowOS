// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;

namespace FlowOS.Web.Account;

/// <summary>
/// #5236 / DEC-121 (its SMS-only ruling 2 is DEC-122's) — what an attempt at the phone door carries between its two steps.
///
/// The door is one field now, so this is small: the number the code went to, plus the invite token and
/// return URL that must survive the round trip. It carried a name, an email and a PASSWORD in the
/// earlier two-phase email registration built for this same issue; DEC-121 removed the door that
/// collected them.
///
/// **It is still sealed, and the number is still the reason.** Step two reads the NUMBER from here and
/// never from the query string: the query copy exists only so the screen can say which number the code
/// went to, and a step two that trusted it would let anyone post a code against any number they chose.
/// Sealed with <see cref="IDataProtector"/> and held in an HttpOnly cookie, it is a value the browser
/// carries and cannot usefully forge.
/// </summary>
internal sealed record PendingRegistration(
    string PhoneKey,
    string? InviteToken,
    string? ReturnUrl,
    DateTimeOffset? SentAtUtc = null,
    // D52-X95 (#12891) — the name a guest of a «Шукаю» form gave with the number; only a new account uses it, so it names the person without the profile gate.
    string? DisplayName = null)
{
    /// How long the door makes a person wait before it sends the code again (D32-A5, as D28-C). Server-side
    /// so a script cannot spend SMS faster than the screen's countdown suggests; the cookie is the clock.
    public static readonly TimeSpan ResendInterval = TimeSpan.FromSeconds(60);

    public int SecondsUntilResend(DateTimeOffset now) =>
        SentAtUtc is { } sent ? Math.Max(0, (int)Math.Ceiling((sent + ResendInterval - now).TotalSeconds)) : 0;

    /// The protector purpose. A purpose is a KEY, not a label — a payload sealed under one purpose
    /// cannot be opened under another, so this string is load-bearing and must not be "tidied".
    /// Namespaced the way every other protector in this codebase is (`FlowOS.<Area>.<Thing>`).
    private const string Purpose = "FlowOS.Account.PendingRegistration";

    public static string Protect(IDataProtectionProvider provider, PendingRegistration pending) =>
        provider.CreateProtector(Purpose).Protect(JsonSerializer.Serialize(pending));

    /// Returns null for anything that is not a payload this server sealed — tampering, a stale blob from
    /// before a key rotation, or an empty field. The caller sends the person back to the number step
    /// rather than trying to salvage it: there is nothing here a partially-trusted value could fill.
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
