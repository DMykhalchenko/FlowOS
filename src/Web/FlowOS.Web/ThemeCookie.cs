// SPDX-License-Identifier: Apache-2.0
using Microsoft.AspNetCore.Http;

namespace FlowOS.Web;

// SSR-side counterpart to wwwroot/js/theme.js. theme.js writes the theme it resolved into this
// cookie on every load, so the server can render the correct data-theme on first paint instead of
// the browser painting a default and JS correcting it after DOMContentLoaded — the flash a
// returning dark-theme visitor saw on every full-page load (auth pages most visibly, since they're
// the pages most likely to be a fresh HTTP request rather than an in-circuit navigation) (#2398).
internal static class ThemeCookie
{
    public const string Name = "flowos-theme";
    public const string Light = "light";
    public const string Dark = "dark";

    // The cookie carries theme.js's resolution, whether it came from an explicit toggle or from
    // prefers-color-scheme (#4129) — the server has no way to read a media query itself, so this is
    // the only channel by which an OS preference can reach first paint. Light is the answer for a
    // request that arrives BEFORE any echo exists (a first-ever visit, or JS off), not a competing
    // default: it used to be one, and two disagreeing "no explicit choice" rules is what #4129 was.
    public static string Resolve(HttpContext? context) =>
        context?.Request.Cookies[Name] is Dark ? Dark : Light;
}
