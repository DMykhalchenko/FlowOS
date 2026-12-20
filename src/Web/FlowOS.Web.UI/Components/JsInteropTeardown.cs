// SPDX-License-Identifier: Apache-2.0
using Microsoft.JSInterop;

namespace FlowOS.Web.Components;

// A navigate-away can cancel a JS-interop call already in flight during DisposeAsync — that surfaces
// as TaskCanceledException/OperationCanceledException, not JSDisconnectedException, and CircuitHost
// logs it as an unhandled circuit exception (flowos-ops#2035/#2059). Both mean the same thing: the
// circuit is gone and there is nothing left to tear down client-side.
internal static class JsInteropTeardown
{
    public static async ValueTask DisposeQuietlyAsync(Func<ValueTask> disposeAction)
    {
        try
        {
            await disposeAction();
        }
        catch (JSDisconnectedException)
        {
        }
        catch (OperationCanceledException)
        {
        }
    }
}
