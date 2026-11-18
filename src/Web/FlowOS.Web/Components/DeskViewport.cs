// SPDX-License-Identifier: Apache-2.0
using Microsoft.JSInterop;

namespace FlowOS.Web.Components;

// D52-D1 (#10828): from 1024 px a sheet is the right-hand panel and a nested choice is a STEP of that panel; below it the sheet over the page stays. «Phone or desk» is a fact of the browser, so
// it is asked once, at the moment of the gesture that needs it (the way option-popover.js is asked), never as a subscription. Where it cannot be asked — no JS, a test host that did not set
// the module up, a disconnected circuit — the answer is «phone»: the sheet, as before.
internal static class DeskViewport
{
    /// <summary>The panel's own line, the width from which a sheet is the right-hand panel.</summary>
    public const int PanelMinWidth = 1024;

    public static async Task<bool> IsDeskAsync(IJSRuntime js, ILogger logger)
    {
        var module = await OptionalJsModule.ImportAsync(js, "viewport", logger);
        if (module is null)
            return false;

        try
        {
            return await module.InvokeAsync<bool>("isAtLeast", PanelMinWidth);
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException or ObjectDisposedException or OperationCanceledException)
        {
            return false;
        }
        finally
        {
            await JsInteropTeardown.DisposeQuietlyAsync(() => module.DisposeAsync());
        }
    }
}
