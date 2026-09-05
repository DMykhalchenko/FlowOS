// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.BuildingBlocks.Domain.Contact;

/// <summary>
/// The stored strings that would denote the same phone number as a given one (#5119).
/// </summary>
/// <remarks>
/// <para><b>The problem this exists for.</b> <see cref="PhoneNumber"/> is a CONTACT value: it strips
/// separators and keeps a leading '+' only when the input had one, deliberately, so a studio sees back
/// roughly what it typed. That makes it unusable as a lookup key — `0671234567`, `380671234567` and
/// `+380671234567` are three stored strings for one phone, and an exact-match query finds whichever one
/// it happens to be handed. Rows written before the entry path was tightened still hold national forms
/// and nothing backfilled them.</para>
///
/// <para><b>Why forms rather than canonicalizing the column.</b> Rewriting stored values to a canonical
/// shape would change what a studio SEES on a client it typed by hand, which is a product change, not a
/// lookup fix. A separate canonical column would work too, but this defect does not need a schema to
/// stop matching wrongly — it needs the query to stop assuming every row is already canonical. So the
/// assumption is dropped instead of enforced.</para>
///
/// <para><b>The forms are derived from <see cref="AccountPhoneKey"/>, never invented here.</b> That type
/// is the project's one answer to "which strings denote the same phone" (DEC-116/DEC-117), including the
/// default-country completion for a plus-less national number. Enumerating variants by a second, private
/// rule is how two mechanisms drift apart while both look right; this one inverts the existing rule
/// rather than paralleling it.</para>
///
/// <para><b>What it deliberately does NOT do.</b> When the input cannot be canonicalized at all — a
/// foreign national number typed by hand, which <see cref="AccountPhoneKey"/> refuses rather than
/// guesses at — this returns the single normalized input and nothing else. Matching stays exactly as
/// narrow as it is today for that case. Widening it would mean guessing a country, which is the thing
/// hard rule #6 forbids and the thing an ambiguous CRM match cannot afford.</para>
///
/// <para><b>Widening a match cannot silently bind the wrong person</b> — the one caller
/// (`TelegramContactSharedHandler`) refuses anything other than exactly one match. So a form that
/// happens to collide with a second client turns into a refusal, not a wrong bind: the failure mode of
/// this change is "still not matched", never "matched to somebody else".</para>
/// </remarks>
public static class PhoneMatchForms
{
    private const string UkraineCountryCode = "380";
    private const int UkraineNationalLength = 9;

    /// <summary>Every stored <see cref="PhoneNumber"/> value that would denote the same phone as
    /// <paramref name="rawPhone"/>. Empty when the input is not a phone number at all — an empty set is
    /// the honest answer there, and a caller's `IN ()` matches nothing rather than everything.</summary>
    public static IReadOnlyList<string> For(string? rawPhone)
    {
        if (!PhoneNumber.TryCreate(rawPhone, out var contact))
            return [];

        // The input itself always stays in the set: whatever matched before this change still matches.
        var forms = new List<string> { contact.Value };

        if (!AccountPhoneKey.TryCreate(contact.Value, out var key))
            return forms;

        var digits = key.Value[1..];

        Add(forms, key.Value);
        Add(forms, digits);

        // The national form is only recoverable for the country whose completion AccountPhoneKey
        // actually implements. For any other country code the trunk prefix is unknown, and inventing
        // one would be the country-guessing this type refuses to do.
        if (digits.StartsWith(UkraineCountryCode, StringComparison.Ordinal)
            && digits.Length == UkraineCountryCode.Length + UkraineNationalLength)
        {
            Add(forms, "0" + digits[UkraineCountryCode.Length..]);
        }

        return forms;
    }

    private static void Add(List<string> forms, string form)
    {
        if (!forms.Contains(form, StringComparer.Ordinal))
            forms.Add(form);
    }
}
