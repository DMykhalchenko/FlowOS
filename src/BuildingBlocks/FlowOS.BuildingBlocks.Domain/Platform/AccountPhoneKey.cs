// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Domain.Platform;

/// <summary>
/// The phone number that identifies an account, in a single canonical form: '+' followed by digits.
/// Deliberately NOT <see cref="Contact.PhoneNumber"/>, which preserves a leading '+' only when the
/// input had one — fine for a contact field, unusable as a key, because 0671234567 and
/// +380671234567 would be two valid values for one person.
///
/// No third-party country-parsing library, ever (hard rule #6). What a value may be completed to a
/// key from depends on how the confirming channel hands back the number — DEC-116/DEC-117:
///  - Telegram contact-share HANDS you the number: always fully international, never typed by the
///    person for this purpose, so canonicalization is "keep the digits, prepend '+'".
///  - An SMS/Gateway reserve channel is GIVEN a number the person typed and only proves ownership of
///    it — the typed value is the only source there is, so a typed-and-confirmed number becomes
///    exactly the key (DEC-117 corrects DEC-116's original "a typed number never becomes the key").
/// A value with an explicit '+' is trusted as already fully international (any country). A value with
/// none is completed to a key ONLY when it is recognizably a Ukrainian mobile number — the same
/// default-country completion `phone-format.js` performs live in the browser, kept identical here so
/// browser and server can never disagree about which nine-digit strings are genuinely Ukrainian
/// (operator codes 39, 5x, 6x, 7x, 9x). Anything else with no '+' is refused, not guessed at.
/// This is a narrow, NAMED residual gap, not a closed one: a foreign national number that happens to
/// start with one of those same digits (a Polish mobile, for one) still completes as if Ukrainian.
/// Closing that fully needs real per-country validation, which hard rule #6 forbids.
/// </summary>
public readonly record struct AccountPhoneKey
{
    private const string UkraineCountryCode = "+380";
    private const int UkraineNationalLength = 9;

    public string Value { get; }

    private AccountPhoneKey(string value) => Value = value;

    public static bool TryCreate(string? value, out AccountPhoneKey key)
    {
        key = default;
        if (string.IsNullOrWhiteSpace(value))
            return false;

        var trimmed = value.Trim();
        var digits = new string(trimmed.Where(char.IsDigit).ToArray());

        if (trimmed.StartsWith('+'))
        {
            // No E.164 country code starts with '0' — a leading zero here means the country is
            // missing, not that it is Ukraine, and is refused rather than guessed at.
            if (digits.Length is < 8 or > 15 || digits.StartsWith('0'))
                return false;

            key = new AccountPhoneKey("+" + digits);
            return true;
        }

        if (!TryCompleteUkrainianMobile(digits, out var national))
            return false;

        key = new AccountPhoneKey(UkraineCountryCode + national);
        return true;
    }

    public static AccountPhoneKey Create(string? value)
    {
        if (!TryCreate(value, out var key))
            throw new InvalidOperationException("account.phone_key_invalid");

        return key;
    }

    public override string ToString() => Value ?? string.Empty;

    // Mirrors phone-format.js's sanitizeDefaultNational + Ukrainian-mobile check exactly (#5144), so
    // a raw form POST that never ran the browser script still canonicalizes to the same key.
    private static bool TryCompleteUkrainianMobile(string digits, out string national)
    {
        national = digits;

        if (national.StartsWith("380", StringComparison.Ordinal))
            national = national[3..];
        if (national.StartsWith('0'))
            national = national[1..];

        return national.Length == UkraineNationalLength && IsUkrainianMobilePrefix(national);
    }

    private static bool IsUkrainianMobilePrefix(string national) =>
        national.StartsWith("39", StringComparison.Ordinal) || national[0] is '5' or '6' or '7' or '9';
}
