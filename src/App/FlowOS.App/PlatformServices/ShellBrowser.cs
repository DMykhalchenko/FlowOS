// SPDX-License-Identifier: Apache-2.0
using FlowOS.ClientHttp;
using FlowOS.Web.Components;

namespace FlowOS.App.PlatformServices;

// The product's own pages in the system browser (Custom Tabs on Android), for the sign-in and for what the app does not do itself yet (#13836).
// The app owns the links of this host (MainActivity), and an address opened without naming a browser is an app link: Android would hand it back to the app. So the browser is named.
public sealed class ShellBrowser(FirstPartyHttpOptions options) : IDeviceReturn
{
    // The person was sent to the web and has not come back yet: what the app shows may be stale by then.
    public bool Away { get; private set; }

    public event Action? CameBack;

    // Every return of the app to the front, from the web or from anywhere else: what counts new things asks again (#13850).
    public event Action? InFront;

    public Task OpenPageAsync(string path)
    {
        Away = true;
        return OpenAsync(new Uri(options.BaseAddress, path), answersTheApp: false);
    }

    // The payment provider's page (#14114): the person comes back from it as from a page of the site.
    public Task OpenPaymentAsync(string address)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out var page) || page.Scheme != Uri.UriSchemeHttps)
            throw new InvalidOperationException("The payment has no https address.");

        Away = true;
        return OpenAsync(page, answersTheApp: false);
    }

    // A named browser keeps every redirect to itself unless it is told that the address answers the app: the sign-in ends in a redirect to the app's own link, often with no touch before it.
    public Task OpenAsync(Uri address, bool answersTheApp) => MainThread.InvokeOnMainThreadAsync(() => TryOpenInNamedBrowser(address, answersTheApp) ? Task.CompletedTask : Browser.Default.OpenAsync(address, BrowserLaunchMode.SystemPreferred));

    // The chat of a messenger (#13890): its own app when the phone has it, else the browser.
    public async Task OpenChatAsync(string address)
    {
        if (Uri.TryCreate(address, UriKind.Absolute, out var chat) && chat.Scheme == Uri.UriSchemeHttps)
            await MainThread.InvokeOnMainThreadAsync(() => Launcher.Default.OpenAsync(chat));
    }

    // The app's window is in front again.
    public void Resumed()
    {
        InFront?.Invoke();
        if (!Away)
            return;

        Away = false;
        CameBack?.Invoke();
    }

#if ANDROID
    private static bool TryOpenInNamedBrowser(Uri address, bool answersTheApp)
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
        if (builder.SetShowTitle(true)?.SetSendToExternalDefaultHandlerEnabled(answersTheApp)?.Build() is not { Intent: { } intent } tab)
            return false;

        intent.SetPackage(browser);
        tab.LaunchUrl(activity, Android.Net.Uri.Parse(address.AbsoluteUri)!);
        return true;
    }
#else
    private static bool TryOpenInNamedBrowser(Uri address, bool answersTheApp) => false;
#endif
}
