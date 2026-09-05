// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Telegram.Application;

/// <summary>
/// The one place a number Telegram vouched for is put into the fully-international form the rest of the
/// product can key on (#5149).
/// </summary>
/// <remarks>
/// <para>Telegram's <c>contact.phone_number</c> is the number the sharer's own account is registered to,
/// so it is fully international BY DEFINITION — but the leading '+' is not guaranteed to be there.
/// Measured on staging: of two numbers that arrived through a contact share, one carried a '+' and one
/// did not, on the same stand. Both forms are real.</para>
///
/// <para><b>Why the fix is here and not in <c>AccountPhoneKey</c>.</b> That type distinguishes its two
/// inputs by the '+': a value that has one is trusted as already international, a value without one is
/// completed only if it matches the shape of a Ukrainian mobile (DEC-116/DEC-117 — the completion exists
/// for numbers a person TYPED). A foreign number arriving without a '+' fits neither branch and is
/// refused outright: 48501234567, 12025550123 and 447700900123 were all rejected. Teaching the key type
/// to accept a plus-less international number would erase the push/pull boundary the two channels are
/// separated by — a hand-typed foreign number would start being guessed at too. So the plus is put on at
/// the ingress instead, and the key type stays country-agnostic.</para>
///
/// <para><b>Only pass a SELF-SHARED contact.</b> Telegram also lets a person forward someone else's card,
/// whose number carries no such guarantee — and prepending a '+' to a national number would turn a value
/// that is correctly refused today into a plausible, wrong key. Both callers apply this after the
/// <c>ContactUserId == FromUserId</c> check that establishes the guarantee.</para>
///
/// <para>Ukrainians never saw this: a plus-less Ukrainian number is 12 digits and completes correctly, so
/// the defect is visible only on a foreign number — on a live person, in production, looking like
/// "registration does not work" with nothing in the log.</para>
/// </remarks>
public static class TelegramVouchedPhone
{
    /// <summary>Returns <paramref name="raw"/> with a leading '+', which is what makes it parse as the
    /// international number it already was. Whitespace-only or null input is returned unchanged, so the
    /// caller's own "unparseable number" branch still reports it rather than seeing a bare "+".</summary>
    public static string? ToInternational(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return raw;

        var trimmed = raw.Trim();

        return trimmed.StartsWith('+') ? trimmed : "+" + trimmed;
    }
}
