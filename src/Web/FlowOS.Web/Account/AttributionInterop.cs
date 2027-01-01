// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Attribution;
using FlowOS.Web.PlatformServices;
using Microsoft.JSInterop;

namespace FlowOS.Web.Account;

// The circuit-side counterpart to AttributionCookie: a connected circuit has no HttpContext, so what wwwroot/js/attribution.js
// captured is read back through JS interop at the moment of conversion. Optional metadata — a failed read never fails the action.
internal sealed class AttributionInterop(IJSRuntime js) : IAttributionReader
{
    public Task<AttributionInfo?> ReadFirstAsync() => ReadAsync("flowosAttribution.get");

    public Task<AttributionInfo?> ReadLastAsync() => ReadAsync("flowosAttribution.getLast");

    private async Task<AttributionInfo?> ReadAsync(string identifier)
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
        // InvalidOperationException: a request of the first-party API has no browser page behind it, so the runtime refuses the call (#14003).
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or InvalidOperationException)
        {
            return null;
        }
    }

    internal sealed record CapturedAttribution(
        string? UtmSource, string? UtmMedium, string? UtmCampaign,
        string? UtmTerm, string? UtmContent, string? ReferrerHost);
}
