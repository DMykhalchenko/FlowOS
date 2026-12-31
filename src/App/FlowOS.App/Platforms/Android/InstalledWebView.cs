// SPDX-License-Identifier: Apache-2.0
using Android.Webkit;
using FlowOS.App.PlatformServices;

namespace FlowOS.App.Platforms.Android;

// The web view of this phone (#13981).
internal static class InstalledWebView
{
    private const string SystemWebView = "com.google.android.webview";

    // The package to update when the web view is too old for the app, else null.
    public static string? TooOldPackage() =>
        ShellWebView.IsTooOld(WebSettings.GetDefaultUserAgent(global::Android.App.Application.Context))
            ? global::Android.Webkit.WebView.CurrentWebViewPackage?.PackageName ?? SystemWebView
            : null;
}
