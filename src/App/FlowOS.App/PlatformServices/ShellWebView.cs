// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;

namespace FlowOS.App.PlatformServices;

// Whether the phone's web view can draw the app, and the page shown when it cannot (#13981).
internal static partial class ShellWebView
{
    // blazor.webview.js does not parse below 80, and the library's colours are made with color-mix, known from 111 (:has and container queries from 105, dvh from 108).
    public const int Lowest = 111;

    // Only a version that was read and is lower stops the app: a web view that names itself in another way is let through.
    public static bool IsTooOld(string? userAgent) =>
        ChromeVersion().Match(userAgent ?? string.Empty) is { Success: true } match
        && int.TryParse(match.Groups[1].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture, out var version)
        && version < Lowest;

    public static string StoreAddress(string package) => $"https://play.google.com/store/apps/details?id={Uri.EscapeDataString(package)}";

    // The same page in the store's own app.
    public static string StoreAppAddress(string package) => $"market://details?id={Uri.EscapeDataString(package)}";

    // Addresses are relative to the root of the app's assets.
    public static string Document(string body, string language, bool dark) =>
        $"""
        <!DOCTYPE html>
        <html lang="{WebUtility.HtmlEncode(language)}" data-theme="{(dark ? "dark" : "light")}">
        <head>
        <meta charset="utf-8">
        <meta name="viewport" content="width=device-width, initial-scale=1">
        <title>FlowOS</title>
        <link rel="stylesheet" href="wwwroot/old-browser.css">
        </head>
        <body>{body}</body>
        </html>
        """;

    [GeneratedRegex(@"\bChrome/(\d+)\.")]
    private static partial Regex ChromeVersion();
}
