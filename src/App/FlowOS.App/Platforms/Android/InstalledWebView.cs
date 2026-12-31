// SPDX-License-Identifier: Apache-2.0
using Android.Content.PM;
using Android.Webkit;
using FlowOS.App.PlatformServices;

namespace FlowOS.App.Platforms.Android;

// The web view of this phone (#13981).
internal static class InstalledWebView
{
    private const string Chrome = "com.android.chrome";
    private const string SystemWebView = "com.google.android.webview";

    // The package to update when the web view is too old for the app, else null.
    public static string? TooOldPackage()
    {
        var context = global::Android.App.Application.Context;
        return ShellWebView.IsTooOld(WebSettings.GetDefaultUserAgent(context)) ? Package(context) : null;
    }

    // Android names the package itself from 8. On 7 the web view is Chrome while Chrome is on, else the system's own.
    private static string Package(global::Android.Content.Context context)
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(26))
            return global::Android.Webkit.WebView.CurrentWebViewPackage?.PackageName ?? SystemWebView;

        try
        {
            return context.PackageManager?.GetApplicationInfo(Chrome, 0) is { Enabled: true } ? Chrome : SystemWebView;
        }
        catch (PackageManager.NameNotFoundException)
        {
            return SystemWebView;
        }
    }
}
