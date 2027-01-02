// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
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

    internal const string PermissionsPolicy = "camera=(), microphone=(), geolocation=(), payment=(), usb=()";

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
    // A `*.host` source does NOT match the bare host, and GA4 posts its hits to the bare ones
    // (analytics.google.com/g/collect, and www.google.com/g/collect once ad_storage is granted) —
    // without them the browser drops every collect request and the stream reads "no data received".
    private const string GtmConnectSrc = "https://*.google-analytics.com https://*.googletagmanager.com https://*.analytics.google.com https://analytics.google.com https://www.google.com";

    // #3518 — the embedded studio-location map is a Maps Embed API IFRAME (google.com/maps/embed/...), not
    // a script; the CSP directive it needs is frame-src, not script-src. Added to the policy ONLY when a
    // browser-restricted key is configured (GoogleMaps:BrowserApiKey), same gating pattern as GTM above —
    // an unconfigured env frames no map.
    private const string GoogleMapsFrameSrc = "https://www.google.com";

    // #14085 — the players of the video a written page shows. On every page, not on the written ones alone: a person walks there from another page without a new document, under the policy of the first.
    private const string VideoFrameSrc = $"{VideoAddress.YouTubePlayer} {VideoAddress.VimeoPlayer}";

    // #3519 — Places Autocomplete in Studio Settings is the Maps JS API, so unlike the embed above it
    // needs the SCRIPT directive: the loader is fetched from maps.googleapis.com and pulls its runtime
    // chunks from maps.gstatic.com, then calls the Places endpoint over fetch (connect-src). Same
    // BrowserApiKey gate as the frame — an unconfigured env widens neither directive, and the settings
    // row falls back to a plain line-field. The image directive stays closed (ADR-0011): this is a
    // data-only autocomplete that renders our own menu, so no Google tile or logo image is fetched.
    // ADR-0024 §3 — the booking widget's framed page is the SECOND surface that cannot live under
    // `frame-ancestors 'none'`, and the exception is narrower than the Mini App's: this exact route, and
    // only for the origins that studio declared (IEmbedFrameAncestors). Anything that yields no list —
    // including the resolver being absent — keeps DENY + 'none'.
    private static readonly PathString EmbedStudioPrefix = "/embed/s";

    private const string GoogleMapsScriptSrc = "https://maps.googleapis.com https://maps.gstatic.com";
    private const string GoogleMapsConnectSrc = "https://maps.googleapis.com";

    // #3537 — there is deliberately NO connect-src entry for a geocoder here any more. #3529 added one for
    // Photon because the BROWSER made that call; the proxy (/geo/suggest) means the browser now calls only
    // `'self'`, so the permission is REMOVED rather than left in place unused. That distinction is the
    // point: a permission nobody currently needs is what the next change re-uses by accident, and the
    // whole purpose of #3537 was to stop the browser reaching a third-party geocoder at all. Google's
    // entries below remain because its path is still an SDK executing in our origin — unproxyable without
    // the server key DEC-074 declined to buy.
    private readonly RequestDelegate _next;
    private readonly bool _isDevelopment;
    private readonly bool _analyticsEnabled;
    private readonly bool _mapsEnabled;
    private readonly bool _googleSuggestionsEnabled;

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
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var headers = context.Response.Headers;
        headers["X-Content-Type-Options"] = "nosniff";
        headers["Referrer-Policy"] = "no-referrer";

        var isMiniApp = context.Request.Path.StartsWithSegments(
            MiniAppPathPrefix, StringComparison.OrdinalIgnoreCase);

        // #9987 (a DAST finding, #9892) — the browser features this app has no use for are switched off, so a script that
        // ever got onto a page cannot ask for them. The list is what FlowOS does NOT do: no page opens the camera or the
        // microphone (a photo is chosen from the file picker), reads the position (a studio's place is an address, not the
        // visitor's), calls the Payment Request API (payment is a redirect to the bank's page) or talks to a USB device.
        // Clipboard and share are not listed: they are not denied by default and the app uses both. The Mini App is the one
        // surface that is not ours to restrict — Telegram's own bridge runs there — and keeps the widened policy below.
        if (!isMiniApp)
            headers["Permissions-Policy"] = PermissionsPolicy;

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
                "manifest-src 'self'; " +
                $"frame-ancestors {TelegramFrameAncestors}";
        }
        else if (await EmbedAncestorsAsync(context) is { Count: > 0 } embedAncestors)
        {
            // No X-Frame-Options, for the reason given for the Mini App above. The rest is the app-wide
            // policy at its strictest: no analytics host and no map frame are ever admitted into a
            // document that renders inside someone else's page.
            headers["Content-Security-Policy"] =
                "default-src 'none'; " +
                "base-uri 'self'; " +
                "style-src 'self' 'unsafe-inline'; " +
                "script-src 'self'; " +
                "connect-src 'self'; " +
                "img-src 'self' data:; " +
                "font-src 'self'; " +
                "manifest-src 'self'; " +
                "frame-src 'none'; " +
                $"frame-ancestors {string.Join(' ', embedAncestors)}";

            // Two parts of the framework add framing headers of their OWN later in the pipeline, and either
            // one alone refuses the frame this branch just allowed: the Razor Components endpoint appends a
            // second `Content-Security-Policy: frame-ancestors 'self'` (browsers enforce every CSP header,
            // so the strictest wins), and antiforgery adds `X-Frame-Options: SAMEORIGIN`. Measured live —
            // the unit-level headers were right and the frame still did not render. So the policy is
            // re-asserted at the last moment before the headers are sent, for this response only; every
            // other response keeps both framework defaults on top of DENY + 'none'.
            var policy = headers["Content-Security-Policy"].ToString();
            context.Response.OnStarting(static state =>
            {
                var (response, value) = ((HttpResponse, string))state;
                response.Headers.Remove("X-Frame-Options");
                response.Headers["Content-Security-Policy"] = value;
                return Task.CompletedTask;
            }, (context.Response, policy));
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
                $"connect-src 'self'{(_analyticsEnabled ? " " + GtmConnectSrc : "")}{(_googleSuggestionsEnabled ? " " + GoogleMapsConnectSrc : "")}; " +
                "img-src 'self' data:; " +
                // #12020 — a guide's how-to clip is a same-origin <video>; without media-src it falls back to default-src 'none' and never loads.
                "media-src 'self'; " +
                "font-src 'self'; " +
                "manifest-src 'self'; " +
                $"frame-src {VideoFrameSrc}{(_mapsEnabled ? $" {GoogleMapsFrameSrc}" : "")}; " +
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

    // `/embed/s/{slug}` and nothing under or beside it. The resolver comes from the request's services so
    // this middleware stays constructible without it — and a host that never registered one refuses the frame.
    private static async Task<IReadOnlyList<string>> EmbedAncestorsAsync(HttpContext context)
    {
        if (!context.Request.Path.StartsWithSegments(EmbedStudioPrefix, StringComparison.OrdinalIgnoreCase, out var rest)
            || rest.Value is not { Length: > 1 } tail)
            return [];

        var slug = tail[1..].TrimEnd('/');
        if (slug.Length == 0 || slug.Contains('/', StringComparison.Ordinal))
            return [];

        var resolver = context.RequestServices?.GetService<FlowOS.Web.Embed.IEmbedFrameAncestors>();
        return resolver is null ? [] : await resolver.ForStudioAsync(slug, context.RequestAborted);
    }
}
