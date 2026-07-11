using Microsoft.AspNetCore.Http;

namespace FlowOS.Web;

// SSR-side counterpart to wwwroot/js/theme.js's localStorage key. theme.js also writes this same
// value to a cookie on every explicit toggle, so the server can render the correct data-theme on
// first paint instead of the browser painting a hardcoded default and JS correcting it after
// DOMContentLoaded — the flash a returning dark-theme visitor saw on every full-page load (auth
// pages most visibly, since they're the pages most likely to be a fresh HTTP request rather than
// an in-circuit navigation) (#2398).
internal static class ThemeCookie
{
    public const string Name = "flowos-theme";
    public const string Light = "light";
    public const string Dark = "dark";

    // PersistentComponentState key (AccountLayout/LandingLayout) — HttpContext is only available
    // during prerendering; once the interactive Server circuit connects it cascades as null, and a
    // component re-render that recomputes straight from HttpContext would silently revert to Light
    // at that point. Persisting the prerender-resolved value keeps it stable across that transition.
    public const string PersistenceKey = "theme";

    // No stored cookie (never explicitly toggled) resolves to Light — unchanged default behaviour,
    // matching theme.js's own "anon default-light" rule; only an explicit past choice overrides it.
    public static string Resolve(HttpContext? context) =>
        context?.Request.Cookies[Name] is Dark ? Dark : Light;
}
