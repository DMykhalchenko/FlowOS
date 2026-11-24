// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Platform.Domain.Tenants;

namespace FlowOS.Web.Embed;

/// <summary>
/// D30-K2 (#7516, DEC-288): the colour of the widget's keys is the space's accent, and the colour set in the widget's own settings overrides it. «Set» means a colour other than the settings' default —
/// the stored value has no «not chosen» state, so the default stands for it (a host who wants exactly the default colour while the space has another accent picks the nearest preset). The accent is
/// checked against the WIDGET's own rule (<see cref="WidgetColour"/>: AA 4.5 : 1 against one of its two inks), not the accent's — the widget draws its key with its own light ink — and an accent that
/// fails it leaves the settings' colour in place, so the key is never unreadable.
/// </summary>
internal static class WidgetColours
{
    public static (string Hex, string InkHex) For(string settingsHex, string settingsInkHex, TenantAccent? accent)
    {
        if (accent is not { } a || !string.Equals(settingsHex, WidgetColour.Default.Hex, StringComparison.OrdinalIgnoreCase))
            return (settingsHex, settingsInkHex);

        var hex = a.Hex.ToLowerInvariant();
        var onLight = WidgetColour.Contrast(hex, WidgetColour.LightInk);
        var onDark = WidgetColour.Contrast(hex, WidgetColour.DarkInk);

        return Math.Max(onLight, onDark) < WidgetColour.MinimumContrast
            ? (settingsHex, settingsInkHex)
            : (hex, onLight >= onDark ? WidgetColour.LightInk : WidgetColour.DarkInk);
    }
}
