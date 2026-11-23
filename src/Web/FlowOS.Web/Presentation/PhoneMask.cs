// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Presentation;

// «+380 67 ••• 12 45» — a number read back to its owner without the whole of it on screen (boards SecurityFull, ContactAsk).
public static class PhoneMask
{
    public static string Of(string? phone)
    {
        var digits = new string((phone ?? string.Empty).Where(char.IsDigit).ToArray());
        if (digits.Length < 9)
            return phone ?? string.Empty;

        return digits.Length == 12 && digits.StartsWith("380", StringComparison.Ordinal)
            ? $"+380 {digits[3..5]} ••• {digits[8..10]} {digits[10..12]}"
            : $"+{digits[..^7]} ••• {digits[^4..^2]} {digits[^2..]}";
    }
}
