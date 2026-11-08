// SPDX-License-Identifier: Apache-2.0
using System.Globalization;

namespace FlowOS.Modules.Platform.Domain.Tenants;

// #7439, DEC-259 (D23-P2): the colour of a space — the fill of its «Записатися» key on the public card and the booking sheet. Six ready colours and a custom one;
// a colour is accepted only when the text of the key holds WCAG AA (4.5 : 1) on it, which is what makes «such a colour cannot be saved» mechanical and the same on
// the server as on the screen. The text of the key is derived, never stored: the light ink of the page's own buttons, or the dark one when only that holds AA — the
// rule `Booking.WidgetColour` already uses for the widget's key, so the two never disagree about whether a colour is readable.
public readonly record struct TenantAccent
{
    public const string InvalidError = "tenant.accent_invalid";
    public const string LowContrastError = "tenant.accent_low_contrast";

    public const string LightInk = "#f8f3ea";
    public const string DarkInk = "#181712";
    public const double MinimumContrast = 4.5;

    // The board SpacePage draws these six. The terracotta is a step darker than the swatch of the board (#b5652c, 3.9 : 1 on the light ink, 4.2 : 1 on the dark one —
    // under AA on both), because «a ready colour is always valid» and DEC-259 forbids saving a colour under 4.5.
    public static readonly IReadOnlyList<TenantAccentPreset> Presets =
    [
        new("olive", "#58733a"),
        new("blue", "#3d5a80"),
        new("plum", "#8a4f7d"),
        new("terracotta", "#a65828"),
        new("teal", "#2f6f6a"),
        new("graphite", "#4a4a4a"),
    ];

    public static readonly TenantAccent Default = Parse(Presets[0].Hex);

    public string Hex { get; }
    public string InkHex { get; }
    public double Ratio { get; }

    private TenantAccent(string hex, string inkHex, double ratio)
    {
        Hex = hex;
        InkHex = inkHex;
        Ratio = ratio;
    }

    public bool IsPreset
    {
        get
        {
            var hex = Hex;
            return Presets.Any(p => p.Hex == hex);
        }
    }

    public static TenantAccent Parse(string? raw)
    {
        var text = Normalise(raw);
        var (inkHex, ratio) = BestInk(text);
        if (ratio < MinimumContrast)
            throw new TenantAccentContrastException(ratio);

        return new TenantAccent(text, inkHex, ratio);
    }

    // The ratio a colour would have, for the row «Контраст кнопки · 5,1 · AA» of a colour that is not saved yet; throws only for something that is not a colour.
    public static double RatioOf(string? raw) => BestInk(Normalise(raw)).Ratio;

    public static double Contrast(string hexA, string hexB)
    {
        var a = Luminance(hexA);
        var b = Luminance(hexB);
        return (Math.Max(a, b) + 0.05) / (Math.Min(a, b) + 0.05);
    }

    private static string Normalise(string? raw)
    {
        var text = raw?.Trim().ToLowerInvariant() ?? string.Empty;
        if (text.Length != 7 || text[0] != '#' || !IsHex(text.AsSpan(1)))
            throw new InvalidOperationException(InvalidError);

        return text;
    }

    private static (string InkHex, double Ratio) BestInk(string hex)
    {
        var onLight = Contrast(hex, LightInk);
        var onDark = Contrast(hex, DarkInk);
        return onLight >= onDark ? (LightInk, onLight) : (DarkInk, onDark);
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

    private static double Luminance(string hex)
    {
        static double Channel(string h, int at) =>
            Linear(int.Parse(h.AsSpan(at, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255d);

        static double Linear(double c) => c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);

        return 0.2126 * Channel(hex, 1) + 0.7152 * Channel(hex, 3) + 0.0722 * Channel(hex, 5);
    }
}
