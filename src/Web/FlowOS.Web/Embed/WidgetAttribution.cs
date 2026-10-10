// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Attribution;

namespace FlowOS.Web.Embed;

// #7256 — a widget booking's attribution. The frame has no first-party storage, so there is no first
// touch to read: the campaign is whatever utm_* the loader copied from the studio's page into the frame
// URL, and the referring site is the studio's own — but only the origin the server found on the studio's
// declared list, never the one the URL merely states.
public static class WidgetAttribution
{
    public static AttributionInfo? From(
        string? utmSource, string? utmMedium, string? utmCampaign, string? utmTerm, string? utmContent,
        string? confirmedHostOrigin) =>
        AttributionInfo.Capture(
            utmSource, utmMedium, utmCampaign, utmTerm, utmContent,
            Uri.TryCreate(confirmedHostOrigin, UriKind.Absolute, out var origin) ? origin.Host : null);
}
