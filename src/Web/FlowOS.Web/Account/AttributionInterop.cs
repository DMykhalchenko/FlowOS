// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Attribution;
using Microsoft.JSInterop;

namespace FlowOS.Web.Account;

// The circuit-side counterpart to AttributionCookie: a connected circuit has no HttpContext, so what wwwroot/js/attribution.js
// captured is read back through JS interop at the moment of conversion. Optional metadata — a failed read never fails the action.
internal static class AttributionInterop
{
    public static Task<AttributionInfo?> ReadFirstAsync(IJSRuntime js) => ReadAsync(js, "flowosAttribution.get");

    public static Task<AttributionInfo?> ReadLastAsync(IJSRuntime js) => ReadAsync(js, "flowosAttribution.getLast");

    private static async Task<AttributionInfo?> ReadAsync(IJSRuntime js, string identifier)
    {
        try
        {
            var captured = await js.InvokeAsync<CapturedAttribution?>(identifier);
            return captured is null
                ? null
                : AttributionInfo.Capture(
                    captured.UtmSource, captured.UtmMedium, captured.UtmCampaign,
                    captured.UtmTerm, captured.UtmContent, captured.ReferrerHost);
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException)
        {
            return null;
        }
    }

    internal sealed record CapturedAttribution(
        string? UtmSource, string? UtmMedium, string? UtmCampaign,
        string? UtmTerm, string? UtmContent, string? ReferrerHost);
}
