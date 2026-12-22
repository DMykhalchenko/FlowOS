// SPDX-License-Identifier: Apache-2.0
using Microsoft.JSInterop;

namespace FlowOS.App;

// The native half of wwwroot/js/share.js, the shell's file of the name the components import (ui-js-web-only-contract.txt). The same result strings as the web
// module, so a caller decides its feedback the same way: «shared», «cancelled», «copied», «failed».
public static class ShellShare
{
    [JSInvokable]
    public static async Task<string> ShareOrCopy(string url, string? title, string? text)
    {
        try
        {
            await MainThread.InvokeOnMainThreadAsync(() => Share.Default.RequestAsync(new ShareTextRequest
            {
                Uri = url,
                Title = title,
                Text = string.IsNullOrEmpty(text) ? null : text,
            }));
            return "shared";
        }
        catch (TaskCanceledException)
        {
            return "cancelled";
        }
        catch (Exception)
        {
            return await CopyOrFail(url);
        }
    }

    [JSInvokable]
    public static Task<bool> CopyText(string text) => TryCopy(text);

    private static async Task<string> CopyOrFail(string text) => await TryCopy(text) ? "copied" : "failed";

    private static async Task<bool> TryCopy(string text)
    {
        try
        {
            await MainThread.InvokeOnMainThreadAsync(() => Clipboard.Default.SetTextAsync(text));
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }
}
