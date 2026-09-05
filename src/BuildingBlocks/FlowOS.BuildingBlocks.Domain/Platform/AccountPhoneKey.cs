// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Domain.Platform;

/// <summary>
/// The phone number that identifies an account, in a single canonical form: '+' followed by digits.
/// Deliberately NOT <see cref="Contact.PhoneNumber"/>, which preserves a leading '+' only when the
/// input had one — fine for a contact field, unusable as a key, because 0671234567 and
/// +380671234567 would be two valid values for one person.
///
/// No country logic, and none may be added (hard rule #6 forbids a third-party parsing library):
/// a key is only ever minted from a Telegram-confirmed number, which is always fully international,
/// so canonicalization is "keep the digits, prepend '+'". A number a person TYPED stays a contact
/// field and never becomes a key — that is what keeps this type country-agnostic and correct.
/// A national form is therefore rejected rather than guessed at: no E.164 country code starts with
/// '0', so a leading zero means the country is missing, not that it is Ukraine.
/// </summary>
public readonly record struct AccountPhoneKey
{
    // Separators a person may type or paste; anything else makes the input something other than a
    // phone number and is refused rather than filtered away. The contact type strips whatever it does
    // not recognise, which is right for a field nobody authenticates against — but silently reading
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
        var body = trimmed.StartsWith('+') ? trimmed[1..] : trimmed;
        if (body.Any(c => !char.IsDigit(c) && !Separators.Contains(c)))
            return false;

        var digits = new string(body.Where(char.IsDigit).ToArray());
        if (digits.Length is < 8 or > 15 || digits.StartsWith('0'))
            return false;

        key = new AccountPhoneKey("+" + digits);
        return true;
    }

    public static AccountPhoneKey Create(string? value)
    {
        if (!TryCreate(value, out var key))
            throw new InvalidOperationException("account.phone_key_invalid");

        return key;
    }

    public override string ToString() => Value ?? string.Empty;
}
