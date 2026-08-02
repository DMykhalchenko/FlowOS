using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace FlowOS.Web.Middleware;

internal sealed class SecurityHeadersMiddleware
{
    // #2971 — the Telegram Mini App is the ONE surface that cannot live under the app-wide policy, and
    // both reasons are hard blocks rather than preferences:
    //   • Telegram renders a Mini App inside its own webview, and on Telegram Web that is an IFRAME.
    //     `frame-ancestors 'none'` + `X-Frame-Options: DENY` refuse to render there at all.
    //   • The Mini App bridge (telegram-web-app.js) is served by telegram.org and is what supplies
    //     initData; `script-src 'self'` blocks it.
    // So this prefix — and nothing else — gets a widened policy. Every other route keeps DENY and
    // 'self', which is the point of scoping it by path instead of relaxing the app-wide header.
    private const string MiniAppPathPrefix = "/telegram-miniapp";

    // Telegram's own origins, enumerated rather than wildcarded: these are the only pages allowed to
    // frame a FlowOS surface. A wildcard here would hand clickjacking to anyone on a telegram.org
    // subdomain, which is a different risk from "Telegram may embed us".
    private const string TelegramFrameAncestors = "https://web.telegram.org https://telegram.org";

    // #2636 — GTM/GA4 hosts, added to the CSP ONLY when a GTM container is configured
    // (Analytics:Gtm:ContainerId). Dev/base has no container, so the strict 'self' policy is unchanged
    // there; a deployed env with a container gets exactly these hosts and nothing wildcarded to the
    // whole web. GTM is still loaded by consent.js/gtm-loader.js only AFTER analytics consent — the CSP
    // permits the host, the consent gate decides whether it is ever fetched.
    // The image directive is deliberately NOT widened — ADR-0011 keeps it 'self' data: (media
    // non-extractability, MediaCspImgSrcGuardTests). GA4 collects via the fetch/beacon directive, not
    // the legacy image pixel, so analytics needs the script directive (load gtm.js/gtag.js) + the
    // fetch/beacon directive (collect) only.
    private const string GtmScriptSrc = "https://www.googletagmanager.com";
    private const string GtmConnectSrc = "https://*.google-analytics.com https://*.googletagmanager.com https://*.analytics.google.com";

    // #3518 — the embedded studio-location map is a Maps Embed API IFRAME (google.com/maps/embed/...), not
    // a script; the CSP directive it needs is frame-src, not script-src. Added to the policy ONLY when a
    // browser-restricted key is configured (GoogleMaps:BrowserApiKey), same gating pattern as GTM above —
    // an unconfigured env keeps the strict no-frames policy unchanged.
    private const string GoogleMapsFrameSrc = "https://www.google.com";

    // #3519 — Places Autocomplete in Studio Settings is the Maps JS API, so unlike the embed above it
    // needs the SCRIPT directive: the loader is fetched from maps.googleapis.com and pulls its runtime
    // chunks from maps.gstatic.com, then calls the Places endpoint over fetch (connect-src). Same
    // BrowserApiKey gate as the frame — an unconfigured env widens neither directive, and the settings
    // row falls back to a plain line-field. The image directive stays closed (ADR-0011): this is a
    // data-only autocomplete that renders our own menu, so no Google tile or logo image is fetched.
    private const string GoogleMapsScriptSrc = "https://maps.googleapis.com https://maps.gstatic.com";
    private const string GoogleMapsConnectSrc = "https://maps.googleapis.com";

    // #3529 — the address-suggestion provider (Geo:SuggestionProvider). Photon is a plain fetch against
    // a JSON endpoint, not an SDK loaded into our origin, so it needs the fetch directive ONLY and the
    // script directive stays closed — strictly stronger than the Google path below, where a
    // Google-served script executes here. Only the configured provider's host is ever added.
    private readonly RequestDelegate _next;
    private readonly bool _isDevelopment;
    private readonly bool _analyticsEnabled;
    private readonly bool _mapsEnabled;
    private readonly bool _googleSuggestionsEnabled;
    private readonly string? _photonConnectSrc;

    public SecurityHeadersMiddleware(RequestDelegate next, IWebHostEnvironment env, IConfiguration config)
    {
        _next = next;
        _isDevelopment = env.IsDevelopment();
        _analyticsEnabled = !string.IsNullOrWhiteSpace(config["Analytics:Gtm:ContainerId"]);
        _mapsEnabled = !string.IsNullOrWhiteSpace(config["GoogleMaps:BrowserApiKey"]);

        // Must mirror StudioSettingsBody's own defaults, or the policy and the component disagree about
        // which provider is live and the suggestions are blocked by a CSP that was never told about them.
        var provider = config["Geo:SuggestionProvider"] is { Length: > 0 } configured ? configured : "photon";
        _googleSuggestionsEnabled = provider == "google" && _mapsEnabled;

        if (provider == "photon")
        {
            var baseUrl = config["Geo:Photon:BaseUrl"] is { Length: > 0 } url ? url : "https://photon.komoot.io";
            // Only the ORIGIN goes into the policy — a CSP source is scheme+host+port, and a path here
            // would silently fail to match the request it is meant to permit.
            _photonConnectSrc = Uri.TryCreate(baseUrl, UriKind.Absolute, out var parsed)
                ? parsed.GetLeftPart(UriPartial.Authority)
                : null;
        }
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var headers = context.Response.Headers;
        headers["X-Content-Type-Options"] = "nosniff";
        headers["Referrer-Policy"] = "no-referrer";

        var isMiniApp = context.Request.Path.StartsWithSegments(
            MiniAppPathPrefix, StringComparison.OrdinalIgnoreCase);

        if (isMiniApp)
        {
            // X-Frame-Options cannot express an allowlist — its only values are DENY and SAMEORIGIN —
            // so it is OMITTED here rather than set to something weaker. Modern browsers prefer CSP
            // frame-ancestors when both are present, but an X-Frame-Options: DENY still blocks in
            // enough clients that sending it would defeat the exception below.
            headers["Content-Security-Policy"] =
                "default-src 'none'; " +
                "base-uri 'self'; " +
                "style-src 'self'; " +
                "script-src 'self' https://telegram.org; " +
                "connect-src 'self'; " +
                "img-src 'self' data:; " +
                "font-src 'self'; " +
                $"frame-ancestors {TelegramFrameAncestors}";
        }
        else
        {
            headers["X-Frame-Options"] = "DENY";
            // 'unsafe-inline' in style-src is required because RadzenDataGrid renders
            // inline style= attributes for column widths and virtual scroll positioning.
            // Remove when RadzenDataGrid is replaced with a native table component.
            headers["Content-Security-Policy"] =
                "default-src 'none'; " +
                "base-uri 'self'; " +
                "style-src 'self' 'unsafe-inline'; " +
                $"script-src 'self'{(_analyticsEnabled ? " " + GtmScriptSrc : "")}{(_googleSuggestionsEnabled ? " " + GoogleMapsScriptSrc : "")}; " +
                $"connect-src 'self'{(_analyticsEnabled ? " " + GtmConnectSrc : "")}{(_googleSuggestionsEnabled ? " " + GoogleMapsConnectSrc : "")}{(_photonConnectSrc is not null ? " " + _photonConnectSrc : "")}; " +
                "img-src 'self' data:; " +
                "font-src 'self'; " +
                $"frame-src {(_mapsEnabled ? GoogleMapsFrameSrc : "'none'")}; " +
                "frame-ancestors 'none'";
        }

        headers["X-Permitted-Cross-Domain-Policies"] = "none";

        // HSTS: only for non-Development — local dev uses plain HTTP and does not go through Cloudflare.
        // Cloudflare also enforces HSTS at the edge (configured in zone Edge Certificates settings),
        // but we set it here as defence-in-depth in case the origin is ever reached directly.
        if (!_isDevelopment)
            headers["Strict-Transport-Security"] = "max-age=31536000; includeSubDomains";

        await _next(context);
    }
}
