// SPDX-License-Identifier: Apache-2.0
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;

namespace FlowOS.Web.Components;

// #8021 — a JS module that only ADDS a gesture or a focus behaviour (sheet-swipe.js, sheet-focus.js) must not be able to take the circuit
// down. A versioned import can fail after a deploy (the asset the old circuit asked for is gone) or on a network error; unguarded, that
// JSException escaped OnAfterRenderAsync, tore the circuit down and reached the prod error alert as an S2 incident (flowos-ops#2451).
// Here a failed load is a Warning and the component carries on without the module: the sheet still opens and closes by its scrim, Escape
// and its keys. A disconnected circuit or a cancelled call is not a fault at all — there is nothing left to attach to.
// #2702 — nor is a module that was DISPOSED between the render that asked and the call: LauncherSheet.OnAfterRenderAsync reached a JSObjectReference that its own
// teardown had already released, ObjectDisposedException escaped, and one circuit died as an S2 on prod (2026-11-09 13:05Z). Same answer: nothing left to attach to.
internal static class OptionalJsModule
{
    public static async ValueTask<IJSObjectReference?> ImportAsync(IJSRuntime js, string module, ILogger logger)
    {
        try
        {
            return await js.InvokeAsync<IJSObjectReference>("import", $"./js/{module}.js?v={FlowOS.Web.AssetVersion.OfScript(module)}");
        }
        catch (JSException ex)
        {
            logger.LogWarning(ex, "JS module {Module} could not be loaded; continuing without it.", module);
            return null;
        }
        catch (Exception ex) when (ex is JSDisconnectedException or OperationCanceledException or ObjectDisposedException)
        {
            return null;
        }
    }

    public static async ValueTask<bool> InvokeVoidAsync(IJSObjectReference? module, ILogger logger, string identifier, params object?[] args)
    {
        if (module is null)
            return false;

        try
        {
            await module.InvokeVoidAsync(identifier, args);
            return true;
        }
        catch (JSException ex)
        {
            logger.LogWarning(ex, "JS module call {Identifier} failed; continuing without it.", identifier);
            return false;
        }
        catch (Exception ex) when (ex is JSDisconnectedException or OperationCanceledException or ObjectDisposedException)
        {
            return false;
        }
    }

    public static async ValueTask<T?> InvokeAsync<T>(IJSObjectReference? module, ILogger logger, string identifier, params object?[] args)
    {
        if (module is null)
            return default;

        try
        {
            return await module.InvokeAsync<T>(identifier, args);
        }
        catch (JSException ex)
        {
            logger.LogWarning(ex, "JS module call {Identifier} failed; continuing without it.", identifier);
            return default;
        }
        catch (Exception ex) when (ex is JSDisconnectedException or OperationCanceledException or ObjectDisposedException)
        {
            return default;
        }
    }

    public static async ValueTask FocusAsync(ElementReference element, ILogger logger)
    {
        try
        {
            await element.FocusAsync();
        }
        catch (JSException ex)
        {
            logger.LogWarning(ex, "Focusing a sheet failed; continuing without it.");
        }
        catch (Exception ex) when (ex is JSDisconnectedException or OperationCanceledException or ObjectDisposedException)
        {
        }
    }
}
