// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Web.Account;

// DEC-365 (#7378) — what a screen or a letter may say about an account the reader has not proved they own. The email shows its first character and its
// domain; the number shows its country code and last four digits. Never more: the number is the one thing the SMS code proved, and the email is the one
// thing the person who proved it is still not entitled to.
public static class PhoneClaimMasks
{
    private const char Dot = '•';

    public static string Email(string email)
    {
        var at = email.LastIndexOf('@');
        if (at < 1)
            return new string(Dot, 3);

        var local = email[..at];
        var shown = local.Length >= 2 ? local[..1] : string.Empty;
        return $"{shown}{new string(Dot, 3)}{email[at..]}";
    }

    // D52-X59 — the namesake tail: «+380 67 111 45 67» → «•• 45 67», the last four digits in pairs, as Phone() ends. The input is free text (a CRM record or an account), so only its digits
    // count; fewer than four is no tail at all (null), never a guess.
    public static string? Tail(string phone)
    {
        var digits = new string([.. phone.Where(char.IsAsciiDigit)]);
        return digits.Length < 4 ? null : $"{Dot}{Dot} {digits[^4..^2]} {digits[^2..]}";
    }

    // +380671112233 → «+380 •• ••• 22 33»: the first three digits, the middle hidden, the last four in pairs.
    public static string Phone(AccountPhoneKey phone)
    {
        var digits = phone.Value.TrimStart('+');
        if (digits.Length < 8)
            return $"+{new string(Dot, digits.Length)}";

        var country = digits[..3];
        var last = digits[^4..];
        var middle = digits.Length - 7;
        var first = Math.Min(2, middle);
        var groups = new List<string> { $"+{country}" };
        if (first > 0)
            groups.Add(new string(Dot, first));
        if (middle - first > 0)
            groups.Add(new string(Dot, middle - first));
        groups.Add(last[..2]);
        groups.Add(last[2..]);
        return string.Join(' ', groups);
    }
}
