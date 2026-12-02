// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Attribution;
using FlowOS.Web.Presentation;

namespace FlowOS.Web.Embed;

// #7256 — a widget booking's attribution. The frame has no first-party storage, so there is no first
// touch to read: the campaign is whatever utm_* the loader copied from the studio's page into the frame
// URL, and the referring site is the studio's own — but only the origin the server found on the studio's
// declared list, never the one the URL merely states.
public static class WidgetAttribution
{
    // The query parameter a hand-off names the studio's site in. wwwroot/js/attribution.js reads the same name.
    public const string HandOffSiteParameter = "fos_ref";

    // DEC-341 (#7635) — a booking made inside the frame came in by the studio's widget, so a frame with no source of the studio's own is
    // marked `widget · flowos` (AttributionChannelClassifier names it Widget); the studio's own utm_source, copied by the loader, wins.
    public static AttributionInfo? From(
        string? utmSource, string? utmMedium, string? utmCampaign, string? utmTerm, string? utmContent,
        string? confirmedHostOrigin)
    {
        var (source, medium) = EntryPointLinks.FillEmpty(utmSource, utmMedium, EntryPointLinks.Widget);
        return AttributionInfo.Capture(
            source, medium, utmCampaign, utmTerm, utmContent,
            Uri.TryCreate(confirmedHostOrigin, UriKind.Absolute, out var origin) ? origin.Host : null);
    }

    // #7263 — a hand-off opens the full booking page in a new tab, and FlowOS pages send no referrer, so that
    // page would see a visitor from nowhere. The link carries what the frame knows instead: the same utm_*
    // and the studio's confirmed site, for the page's own first-touch capture to store.
    public static string HandOffQuery(AttributionInfo? attribution)
    {
        if (attribution is not { IsEmpty: false } a)
            return string.Empty;

        (string Name, string? Value)[] pairs =
        [
            ("utm_source", a.UtmSource), ("utm_medium", a.UtmMedium), ("utm_campaign", a.UtmCampaign),
            ("utm_term", a.UtmTerm), ("utm_content", a.UtmContent), (HandOffSiteParameter, a.ReferrerHost),
        ];
        return "?" + string.Join('&', pairs.Where(p => p.Value is not null).Select(p => $"{p.Name}={Uri.EscapeDataString(p.Value!)}"));
    }
}
