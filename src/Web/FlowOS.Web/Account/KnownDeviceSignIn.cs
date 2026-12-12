// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Identity;

namespace FlowOS.Web.Account;

// #12717 / DEC-337 item 5 — the two facts a sign-in leaves about the device it came from, both read from the request and nothing else: a
// short «browser · OS» and the way the person signed in. No IP, no city, no raw User-Agent: the label is all that is kept.
internal static class KnownDeviceSignIn
{
    internal const string CookieName = "flow_device";

    // Browsers cap a cookie's life at 400 days; every sign-in sets it again, so a device in use never loses its mark.
    internal static readonly TimeSpan CookieLifetime = TimeSpan.FromDays(400);

    // The order matters: Edge, Opera and Samsung Internet all say «Chrome» too, and Chrome on iOS says «Safari».
    internal static string LabelOf(string? userAgent)
    {
        if (string.IsNullOrWhiteSpace(userAgent))
            return string.Empty;

        var browser = userAgent switch
        {
            _ when userAgent.Contains("Edg/", StringComparison.Ordinal) || userAgent.Contains("EdgA/", StringComparison.Ordinal) => "Edge",
            _ when userAgent.Contains("OPR/", StringComparison.Ordinal) => "Opera",
            _ when userAgent.Contains("SamsungBrowser/", StringComparison.Ordinal) => "Samsung Internet",
            _ when userAgent.Contains("Firefox/", StringComparison.Ordinal) || userAgent.Contains("FxiOS/", StringComparison.Ordinal) => "Firefox",
            _ when userAgent.Contains("Chrome/", StringComparison.Ordinal) || userAgent.Contains("CriOS/", StringComparison.Ordinal) => "Chrome",
            _ when userAgent.Contains("Safari/", StringComparison.Ordinal) => "Safari",
            _ => string.Empty,
        };

        var os = userAgent switch
        {
            _ when userAgent.Contains("iPhone", StringComparison.Ordinal) || userAgent.Contains("iPad", StringComparison.Ordinal) => "iOS",
            _ when userAgent.Contains("Android", StringComparison.Ordinal) => "Android",
            _ when userAgent.Contains("Windows", StringComparison.Ordinal) => "Windows",
            _ when userAgent.Contains("Mac OS X", StringComparison.Ordinal) || userAgent.Contains("Macintosh", StringComparison.Ordinal) => "macOS",
            _ when userAgent.Contains("CrOS", StringComparison.Ordinal) => "ChromeOS",
            _ when userAgent.Contains("Linux", StringComparison.Ordinal) => "Linux",
            _ => string.Empty,
        };

        return (browser, os) switch
        {
            ("", "") => string.Empty,
            ("", _) => os,
            (_, "") => browser,
            _ => $"{browser} · {os}",
        };
    }

    // The doors do not say how they signed the person in (they all end in SignInAsync), so the way is read from the route that ran. Anything not named
    // here is the phone: the one-time code door, the registration doors and the restore doors all end there, and the phone is the account's main way (D33-S1).
    internal static SignInWay WayOf(PathString path)
        => path switch
        {
            _ when path.StartsWithSegments("/account/passkey") => SignInWay.Passkey,
            _ when path.StartsWithSegments("/account/telegram-signin") || path.StartsWithSegments("/signin-telegram") => SignInWay.Telegram,
            _ when path.StartsWithSegments("/account/google-callback") || path.StartsWithSegments("/account/google-challenge") => SignInWay.Google,
            _ when path.StartsWithSegments("/account/facebook-callback") || path.StartsWithSegments("/account/facebook-challenge") || path.StartsWithSegments("/account/complete-facebook-signup") => SignInWay.Facebook,
            _ when path.StartsWithSegments("/account/login") || path.StartsWithSegments("/account/reset-password") => SignInWay.EmailAndPassword,
            _ => SignInWay.Phone,
        };
}
