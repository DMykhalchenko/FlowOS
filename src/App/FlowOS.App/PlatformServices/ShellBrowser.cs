// SPDX-License-Identifier: Apache-2.0
using FlowOS.ClientHttp;

namespace FlowOS.App.PlatformServices;

// The product's own pages in the system browser (Custom Tabs on Android), for the sign-in and for what the app does not do itself yet (#13836).
// The app owns the links of this host (MainActivity), and an address opened without naming a browser is an app link: Android would hand it back to the app. So the browser is named.
internal sealed class ShellBrowser(FirstPartyHttpOptions options)
{
    // The person was sent to the web and has not come back yet: what the app shows may be stale by then.
    public bool Away { get; private set; }

    public event Action? CameBack;

    public Task OpenPageAsync(string path)
    {
        Away = true;
        return OpenAsync(new Uri(options.BaseAddress, path));
    }

    public Task OpenAsync(Uri address) => MainThread.InvokeOnMainThreadAsync(() => TryOpenInNamedBrowser(address) ? Task.CompletedTask : Browser.Default.OpenAsync(address, BrowserLaunchMode.SystemPreferred));

    // The app's window is in front again.
    public void Resumed()
    {
        if (!Away)
            return;

        Away = false;
        CameBack?.Invoke();
    }

#if ANDROID
    private static bool TryOpenInNamedBrowser(Uri address)
    {
        if (Platform.CurrentActivity is not { PackageManager: { } packages } activity)
            return false;

        using var service = new Android.Content.Intent(AndroidX.Browser.CustomTabs.CustomTabsService.ActionCustomTabsConnection);
#pragma warning disable CA1422 // The replacement needs 33; the app starts at 24 and the old form still answers.
        var able = packages.QueryIntentServices(service, 0).Select(found => found.ServiceInfo?.PackageName).OfType<string>().ToList();
#pragma warning restore CA1422
        // The person's default browser when it can draw a tab over the app, else another that can.
        if (able.Count == 0 || AndroidX.Browser.CustomTabs.CustomTabsClient.GetPackageName(activity, able) is not { } browser)
            return false;

        using var builder = new AndroidX.Browser.CustomTabs.CustomTabsIntent.Builder();
        var tab = builder.SetShowTitle(true).Build();
        tab.Intent.SetPackage(browser);
        tab.LaunchUrl(activity, Android.Net.Uri.Parse(address.AbsoluteUri)!);
        return true;
    }
#else
    private static bool TryOpenInNamedBrowser(Uri address) => false;
#endif
}
