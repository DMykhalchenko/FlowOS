// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.Identity;

/// <summary>Masks a phone or a Telegram id to its last four digits (#5879 — the ratified floor).</summary>
public static class PhoneMask
{
    private const string Ukraine = "+380";
    private const int UkraineLength = 13;

    public static string Phone(string canonical)
    {
        var digits = new string([.. canonical.Where(char.IsDigit)]);
        if (digits.Length < 4)
            return "••••";

        var last4 = digits[^4..];
        return canonical.StartsWith(Ukraine, StringComparison.Ordinal) && canonical.Length == UkraineLength
            ? $"{Ukraine} •• ••• {last4[..2]} {last4[2..]}"
            : $"•••• {last4}";
    }

    public static string TelegramId(long telegramUserId)
    {
        var s = telegramUserId.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return $"tg …{(s.Length <= 4 ? s : s[^4..])}";
    }
}
