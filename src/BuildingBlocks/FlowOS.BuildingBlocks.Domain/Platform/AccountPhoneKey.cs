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
/// none is completed to a key ONLY when it MATCHES THE SHAPE of a Ukrainian mobile number — the same
/// default-country completion `phone-format.js` performs live in the browser, kept identical here so
/// browser and server can never disagree about which nine-digit strings get completed. This is a
/// pattern match, not verification: nothing here can tell a genuine Ukrainian number from a foreign
/// one that happens to share the same shape (operator codes 39, 5x, 6x, 7x, 9x), so a foreign national
/// number in that shape (a Polish mobile, for one) still completes as if Ukrainian. That is a narrow,
/// NAMED residual gap, not a closed one — closing it fully needs real per-country validation, which
/// hard rule #6 forbids. Anything that does NOT match the shape, with no '+', is refused outright
/// rather than guessed at.
/// </summary>
public readonly record struct AccountPhoneKey
{
    private const string UkraineCountryCode = "+380";
    private const int UkraineNationalLength = 9;

    // Separators a person may type or paste; anything else makes the input something other than a
    // phone number and is refused rather than filtered away (#5142) — silently reading
    // "user-380501234567" as a key would let unrelated input resolve to somebody's account.
    private const string Separators = " -()./\u00a0";

    public string Value { get; }

    private AccountPhoneKey(string value) => Value = value;

    public static bool TryCreate(string? value, out AccountPhoneKey key)
    {
        key = default;
        if (string.IsNullOrWhiteSpace(value))
            return false;

        var trimmed = value.Trim();
        var hasPlus = trimmed.StartsWith('+');
        var body = hasPlus ? trimmed[1..] : trimmed;

        if (body.Any(c => !char.IsDigit(c) && !Separators.Contains(c)))
            return false;

        var digits = new string(body.Where(char.IsDigit).ToArray());

        if (hasPlus)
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

    /// <summary>
    /// Every value that <see cref="TryCreate"/> would canonicalize to THIS key, so a stored column can
    /// be compared canonically by a database query that cannot call <see cref="TryCreate"/> itself.
    /// </summary>
    /// <remarks>
    /// #5403/#5405. A guard that asks <c>PhoneNumber == key.Value</c> answers a narrower question than
    /// the one it means: it finds accounts whose number is stored in the canonical SPELLING, not
    /// accounts holding the number. Two production rows were stored in local form, so that comparison
    /// missed them — and a miss reads exactly like "nobody holds this number", which is how a door
    /// written to refuse a duplicate created one instead.
    ///
    /// This is the INVERSE of <see cref="TryCompleteUkrainianMobile"/> and must stay that way: the
    /// forms below are precisely the ones it accepts, so a change there is a change here. Anything
    /// outside the Ukrainian-mobile shape has exactly one form — its own canonical value — because
    /// TryCreate refuses to complete it at all.
    ///
    /// Separator spellings ("063 340 11 01") are deliberately NOT enumerated: they are unbounded, no
    /// write path in the product produces one, and #5405 normalizes what history left. This set is
    /// meant for a SQL <c>IN</c>, so it stays finite and derived rather than guessed.
    /// </remarks>
    public IReadOnlyList<string> EquivalentStoredForms()
    {
        var canonical = Value ?? string.Empty;

        if (!canonical.StartsWith(UkraineCountryCode, StringComparison.Ordinal))
            return [canonical];

        var national = canonical[UkraineCountryCode.Length..];
        if (national.Length != UkraineNationalLength || !IsUkrainianMobilePrefix(national))
            return [canonical];

        return [canonical, canonical[1..], "0" + national, national];
    }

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

    // A shape check, not a verification: this cannot and does not tell a real Ukrainian mobile number
    // from a foreign one that happens to start with the same digits (#5144's named residual gap).
    private static bool IsUkrainianMobilePrefix(string national) =>
        national.StartsWith("39", StringComparison.Ordinal) || national[0] is '5' or '6' or '7' or '9';
}
