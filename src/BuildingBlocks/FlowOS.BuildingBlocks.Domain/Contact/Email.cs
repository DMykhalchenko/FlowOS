// SPDX-License-Identifier: Apache-2.0
using System.Net.Mail;

namespace FlowOS.BuildingBlocks.Domain.Contact;

/// <summary>
/// A validated, normalized email address. Parsing is delegated to the BCL
/// <see cref="MailAddress"/> (no third-party package) and the value is normalized to a trimmed,
/// lower-cased canonical form. Display-name forms ("Name &lt;a@b&gt;") are rejected — the whole input
/// must be the address. Callers that want a domain-specific error key use <see cref="TryCreate"/> and
/// throw their own dot-namespaced <see cref="InvalidOperationException"/>.
/// </summary>
public readonly record struct Email
{
    public string Value { get; }

    private Email(string value) => Value = value;

    public static bool TryCreate(string? value, out Email email)
    {
        email = default;
        if (string.IsNullOrWhiteSpace(value))
            return false;

        var normalized = value.Trim().ToLowerInvariant();
        if (!MailAddress.TryCreate(normalized, out var parsed)
            || !string.Equals(parsed.Address, normalized, StringComparison.Ordinal))
        {
            return false;
        }

        email = new Email(parsed.Address);
        return true;
    }

    public static Email Create(string? value)
    {
        if (!TryCreate(value, out var email))
            throw new InvalidOperationException("contact.email_invalid");

        return email;
    }

    public override string ToString() => Value ?? string.Empty;
}
