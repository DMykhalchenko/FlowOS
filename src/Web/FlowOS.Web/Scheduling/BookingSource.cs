// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Attribution;

namespace FlowOS.Web.Scheduling;

/// <summary>
/// #7256 — a booking's attribution as the one line a host reads beside it: the campaign's source and,
/// when it has one, its name; with no campaign, the site the visitor came from. Null when there is
/// nothing to say, so the surface draws no line rather than an empty one.
/// </summary>
public static class BookingSource
{
    public static string? Describe(AttributionInfo? attribution)
    {
        if (attribution is not { } a) return null;

        if (a.UtmSource is not null)
            return a.UtmCampaign is null ? a.UtmSource : $"{a.UtmSource} · {a.UtmCampaign}";

        return a.UtmCampaign ?? a.ReferrerHost;
    }
}
