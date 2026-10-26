// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using FlowOS.BuildingBlocks.Domain.Contact;

namespace FlowOS.Modules.Platform.Domain.Conversion;

public enum LeadContactKind
{
    Phone = 1,
    Telegram = 2,
}

/// <summary>
/// How to reach the applicant of <c>/bring-flowos</c> — one field on the board («Як з вами звʼязатися»), a phone or
/// a Telegram handle (DEC-312). A NEW personal datum: its only purpose is to answer this application, it is shown in
/// full only through the audited key and anonymised when the lead closes (DEC-323), and it is never passed to a
/// space or a student. The value is normalised, so the dedupe key <c>(Contact, City)</c> is a plain comparison.
/// </summary>
public readonly record struct LeadContact
{
    public const int MaxLength = 64;

    // Telegram's own rule for a username: 5–32 letters, digits or underscores, starting with a letter.
    private static readonly Regex TelegramHandle = new("^[A-Za-z][A-Za-z0-9_]{4,31}$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public LeadContactKind Kind { get; }

    public string Value { get; }

    private LeadContact(LeadContactKind kind, string value)
    {
        Kind = kind;
        Value = value;
    }

    public static bool TryParse(string? raw, out LeadContact contact)
    {
        contact = default;
        var trimmed = raw?.Trim() ?? string.Empty;
        if (trimmed.Length == 0 || trimmed.Length > MaxLength)
            return false;

        // A handle is written with its «@» (the board: «телефон або Telegram»; owner 2026-10-26: «телефон или @handle»).
        // Without it a bare word — a first name typed into the field — would be stored as somebody's handle.
        if (trimmed.StartsWith('@'))
        {
            var handle = trimmed[1..];
            if (!TelegramHandle.IsMatch(handle))
                return false;

            contact = new LeadContact(LeadContactKind.Telegram, "@" + handle.ToLowerInvariant());
            return true;
        }

        // PhoneNumber.TryCreate drops what it does not understand instead of refusing it, so «+380 99 000 11 22 not-a-number»
        // would come back as a phone. A contact the applicant typed must be a phone and nothing else: only the
        // characters a phone is written with.
        if (!trimmed.All(c => char.IsAsciiDigit(c) || c is '+' or ' ' or '-' or '(' or ')' or '.'))
            return false;

        if (!PhoneNumber.TryCreate(trimmed, out var phone))
            return false;

        contact = new LeadContact(LeadContactKind.Phone, phone.Value);
        return true;
    }

    /// <summary>
    /// The contact as the lead list shows it (board <c>PlatformLeads</c>, DEC-323): a phone by its last four digits
    /// («••• 54 10»), a handle by its first and last letter («@k•••a»). Never enough to reach the person.
    /// </summary>
    public string Mask() => Kind switch
    {
        LeadContactKind.Telegram => $"@{Value[1]}•••{Value[^1]}",
        _ => MaskPhone(Value),
    };

    private static string MaskPhone(string value)
    {
        var digits = new string([.. value.Where(char.IsAsciiDigit)]);
        return digits.Length < 4 ? "•••" : $"••• {digits[^4..^2]} {digits[^2..]}";
    }

    /// <summary>Rebuilds a stored contact; the stored value was normalised by <see cref="TryParse"/>.</summary>
    public static LeadContact Restore(LeadContactKind kind, string value) => new(kind, value);
}
