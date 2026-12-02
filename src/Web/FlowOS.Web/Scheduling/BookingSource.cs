// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Attribution;
using FlowOS.Web.Presentation;

namespace FlowOS.Web.Scheduling;

/// <summary>
/// #7256 — a booking's attribution as the one line a host reads beside it: the campaign's source and,
/// when it has one, its name; with no campaign, the site the visitor came from. Null when there is
/// nothing to say, so the surface draws no line rather than an empty one.
/// DEC-341 (#7635): a FlowOS entry point says so — «qr · flowos» — so the host can tell the poster from a campaign
/// that happens to be named the same; any other medium stays unsaid, as before.
/// </summary>
public static class BookingSource
{
    public static string? Describe(AttributionInfo? attribution)
    {
        if (attribution is not { } a) return null;

        if (a.UtmSource is not null)
        {
            var source = string.Equals(a.UtmMedium, EntryPointLinks.Medium, StringComparison.OrdinalIgnoreCase)
                ? $"{a.UtmSource} · {EntryPointLinks.Medium}"
                : a.UtmSource;
            return a.UtmCampaign is null ? source : $"{source} · {a.UtmCampaign}";
        }

        return a.UtmCampaign ?? a.ReferrerHost;
    }
}
