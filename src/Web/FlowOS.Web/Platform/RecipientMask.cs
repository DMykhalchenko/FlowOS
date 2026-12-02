// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Platform;

/// <summary>
/// DEC-305 (D34-D2, board PlatformDelivery) — «кому» as the operator sees it: the last four digits of the phone («••• 90 11»), or the
/// first letter and the domain of the e-mail («o•••@gmail.com»), or nothing but «•••». Never the whole address: the operator triages
/// by it, and the list is a queue list of masked rows (ADR-0022 §2).
/// </summary>
public static class RecipientMask
{
    public const string Hidden = "•••";

    public static string Of(string? phone, string? email)
    {
        var digits = new string((phone ?? string.Empty).Where(char.IsAsciiDigit).ToArray());
        if (digits.Length >= 4)
            return $"{Hidden} {digits[^4..^2]} {digits[^2..]}";

        var at = email?.IndexOf('@', StringComparison.Ordinal) ?? -1;
        if (email is not null && at > 0 && at < email.Length - 1)
            return $"{email[0]}{Hidden}{email[at..]}";

        return Hidden;
    }
}
