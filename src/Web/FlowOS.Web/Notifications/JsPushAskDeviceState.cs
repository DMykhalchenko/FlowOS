// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.PlatformServices;
using Microsoft.JSInterop;

namespace FlowOS.Web.Notifications;

internal sealed class JsPushAskDeviceState(IJSRuntime js) : IPushAskDeviceState
{
    public async Task<PushAskDeviceReading?> ReadAsync()
    {
        try
        {
            var state = await js.InvokeAsync<string>("flowosPushState");
            var declinedMs = await js.InvokeAsync<double?>("flowosPushAskDeclinedAt");
            return new PushAskDeviceReading(state, declinedMs is { } ms ? DateTimeOffset.FromUnixTimeMilliseconds((long)ms) : null);
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or InvalidOperationException)
        {
            return null;
        }
    }

    public async Task RecordDeclineAsync()
    {
        try
        {
            await js.InvokeAsync<double?>("flowosPushAskDeclinedAt", true);
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or InvalidOperationException)
        {
            // Storage unavailable: the ask may come back sooner; nothing else to do.
        }
    }
}
