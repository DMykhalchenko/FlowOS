// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Domain.Contact;

/// <summary>
/// A lightly-validated, normalized phone number. Phone is contact-only here (not an SMS routing
/// channel), so this is a deliberately minimal, country-agnostic value object — no third-party
/// parsing library (hard rule #6). Separators (spaces, hyphens, parentheses, dots) are stripped, an
/// optional leading '+' is preserved, and the result must be 8–15 digits (E.164 length bounds).
/// Callers that want a domain-specific error key use <see cref="TryCreate"/> and throw their own.
/// </summary>
public readonly record struct PhoneNumber
{
    public string Value { get; }

    private PhoneNumber(string value) => Value = value;

    public static bool TryCreate(string? value, out PhoneNumber phone)
    {
        phone = default;
        if (string.IsNullOrWhiteSpace(value))
            return false;

        var normalized = Normalize(value);
        if (!IsValid(normalized))
            return false;

        phone = new PhoneNumber(normalized);
        return true;
    }

    public static PhoneNumber Create(string? value)
    {
        if (!TryCreate(value, out var phone))
            throw new InvalidOperationException("contact.phone_invalid");

        return phone;
    }

    // Strip everything but digits, restoring a single leading '+' when the input had one.
    private static string Normalize(string value)
    {
        var trimmed = value.Trim();
        var digits = new string(trimmed.Where(char.IsDigit).ToArray());
        return trimmed.StartsWith('+') ? "+" + digits : digits;
    }

    private static bool IsValid(string normalized)
    {
        var digits = normalized.StartsWith('+') ? normalized[1..] : normalized;
        return digits.Length is >= 8 and <= 15;
    }

    public override string ToString() => Value ?? string.Empty;
}
