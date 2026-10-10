// SPDX-License-Identifier: Apache-2.0
using System.Globalization;

namespace FlowOS.Modules.Booking.Domain.ValueObjects;

// The fill of the booking widget's trigger and confirm key (docs/ui/components/BookingWidgetSettings).
// A colour is accepted only when one of the two label inks holds WCAG AA (4.5:1) on it — the rule
// that makes "an invalid colour is not accepted" mechanical. The ink is derived, never stored.
public readonly record struct WidgetColour
{
    public const string InvalidError = "widget.colour_invalid";
    public const string LowContrastError = "widget.colour_low_contrast";

    public const string LightInk = "#ebe2cf";
    public const string DarkInk = "#181712";
    public const double MinimumContrast = 4.5;

    public static readonly WidgetColour Default = new("#495e30", LightInk);

    public string Hex { get; }
    public string InkHex { get; }

    private WidgetColour(string hex, string inkHex)
    {
        Hex = hex;
        InkHex = inkHex;
    }

    public static WidgetColour Parse(string? raw)
    {
        var text = raw?.Trim().ToLowerInvariant() ?? string.Empty;
        if (text.Length != 7 || text[0] != '#' || !IsHex(text.AsSpan(1)))
            throw new InvalidOperationException(InvalidError);

        var onLight = Contrast(text, LightInk);
        var onDark = Contrast(text, DarkInk);
        if (Math.Max(onLight, onDark) < MinimumContrast)
            throw new InvalidOperationException(LowContrastError);

        return new WidgetColour(text, onLight >= onDark ? LightInk : DarkInk);
    }

    public static double Contrast(string hexA, string hexB)
    {
        var a = Luminance(hexA);
        var b = Luminance(hexB);
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    private static bool IsHex(ReadOnlySpan<char> text)
    {
        foreach (var c in text)
        {
            if (c is not ((>= '0' and <= '9') or (>= 'a' and <= 'f')))
                return false;
        }

        return true;
    }

    // WCAG 2.x relative luminance.
    private static double Luminance(string hex)
    {
        static double Channel(string hex, int offset)
        {
            var value = int.Parse(hex.AsSpan(offset, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255d;
            return value <= 0.03928 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
        }

        return (0.2126 * Channel(hex, 1)) + (0.7152 * Channel(hex, 3)) + (0.0722 * Channel(hex, 5));
    }

    public override string ToString() => Hex;
}
