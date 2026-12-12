// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Analytics;

namespace FlowOS.Web.Account;

/// <summary>
/// #2636, #11954 — the one-shot conversion marker a NEW account's first redirect carries, whatever door made the account
/// (the phone code, Google with its phone step, Telegram, a guest booking a studio-less class). gtm-loader.js fires
/// <c>signup_complete</c> from it once and strips it, so a refresh never repeats it. Only a door that has just created the
/// account may call this: a returning sign-in carrying it would count a signup that did not happen.
/// </summary>
internal static class SignupCompleteEvent
{
    internal const string Query = "fos_evt=signup_complete";
    internal const string EventName = "signup_complete";

    /// <summary>
    /// #11962 — the first screen of a new account, counted once: from the server when the visitor consented and the server can send
    /// (then the address stays clean), otherwise by the browser marker as before.
    /// </summary>
    internal static string ForNewAccount(HttpContext http, string localUrl, RegistrationIntent? intent)
    {
        var parameters = intent is { } known
            ? new Dictionary<string, string> { ["intent"] = RegistrationIntentCookie.ToQueryValue(known) }
            : null;
        var counted = http.RequestServices.GetService<IServerConversions>()?.TryCount(http, EventName, parameters) == true;
        return counted ? localUrl : AppendTo(localUrl, intent);
    }

    // A first screen on an untagged route (AnalyticsRoutes: /s, /p, /events, /invite and the rest) loads no tag (DEC-331), so nothing there could fire the
    // marker: it is left off rather than left standing in an address a person may share.
    internal static string AppendTo(string localUrl, RegistrationIntent? intent)
    {
        var fragmentAt = localUrl.IndexOf('#', StringComparison.Ordinal);
        var path = fragmentAt < 0 ? localUrl : localUrl[..fragmentAt];
        var fragment = fragmentAt < 0 ? string.Empty : localUrl[fragmentAt..];
        var queryAt = path.IndexOf('?', StringComparison.Ordinal);
        if (AnalyticsRoutes.KindOf(new PathString(queryAt < 0 ? path : path[..queryAt])) == AnalyticsRouteKind.None)
            return localUrl;
        var separator = path.Contains('?', StringComparison.Ordinal) ? '&' : '?';
        var parameter = intent is { } known ? $"&fos_ep_intent={RegistrationIntentCookie.ToQueryValue(known)}" : string.Empty;
        return $"{path}{separator}{Query}{parameter}{fragment}";
    }
}
