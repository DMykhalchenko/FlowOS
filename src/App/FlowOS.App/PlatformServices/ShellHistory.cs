// SPDX-License-Identifier: Apache-2.0
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace FlowOS.App.PlatformServices;

// The history of the web view, which is the phone's «back».
public static class ShellHistory
{
    /// <summary>The app showed another page before this one, so «back» has where to go.</summary>
    public static async Task<bool> HasPageBehindAsync(this IJSRuntime js)
    {
        try
        {
            return await js.GetValueAsync<int>("history.length") > 1;
        }
        catch (JSException)
        {
            return false;
        }
    }

    /// <summary>A step back; a page opened by a link from outside has none and gives its place to <paramref name="otherwise"/>.</summary>
    public static async Task LeavePageAsync(this IJSRuntime js, NavigationManager navigation, string otherwise)
    {
        try
        {
            if (await js.HasPageBehindAsync())
            {
                await js.InvokeVoidAsync("history.back");
                return;
            }
        }
        catch (JSException)
        {
            // The other page is still reached by its own address, below.
        }

        navigation.NavigateTo(otherwise, replace: true);
    }
}
