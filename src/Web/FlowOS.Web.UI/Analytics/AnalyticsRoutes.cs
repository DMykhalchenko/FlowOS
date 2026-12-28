// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Analytics;

/// <summary>What a route is to the tag layer (DEC-331, #10029).</summary>
public enum AnalyticsRouteKind
{
    /// <summary>No container, no notice: <c>/s</c>, <c>/p</c>, <c>/help</c>, the guest booking, <c>/embed/*</c> and a gift's link.</summary>
    None,

    /// <summary>The public marketing, legal and SEO pages (<c>/classes</c>, <c>/guides</c>): container, notice and <c>page_view</c>.</summary>
    Marketing,

    /// <summary>The app: the container only (after a consent already given), no notice, and the container
    /// sends no <c>page_view</c> — only the owner's exception, <c>workspace_tile_open</c> from «Меню».</summary>
    App,
}

/// <summary>
/// The one list of routes for the tag layer (DEC-331, D40-A1/K1/K3, #10029). The cookie notice and
/// <c>page_view</c> belong to the public marketing and legal pages only. The app carries the container so
/// <c>workspace_tile_open</c> can reach GA4, tagged <c>route_kind=app</c> so the Google tag sends no
/// <c>page_view</c> there. <c>/s</c>, <c>/p</c>, a studio's content pages <c>/pages/*</c>, <c>/help</c>, the guest booking, <c>/embed/*</c> and
/// <c>/gift/*</c> (its address is the credential, #11551) carry nothing, so no third-party tag can run there.
/// </summary>
public static class AnalyticsRoutes
{
    // #12752 — /events/{SlotId}/book (guest booking) and /invite/{Token} (an invitation; the address is the credential) are booking routes of a space.
    // #12645 — /pages/{TenantSlug}/{Slug} is a studio's own public content page, a tenant surface like /s and /p (D40-A1): no tag there either.
    private static readonly string[] UntaggedPrefixes = ["/s", "/p", "/pages", "/help", "/embed", "/gift", "/m", "/b", "/events", "/invite"];

    // The public indexable SEO families (#11359): the class catalogue /classes[/city[/group[/district]]] and the guides /guides[/slug]. An organic landing on them is the reason they exist, so they carry
    // the container after consent, the notice and page_view like the landing does. The /en twin reaches here as the same root path (PublicLanguageMiddleware strips the prefix), and
    // /s/{slug}/classes is under /s, never under /classes.
    private static readonly string[] MarketingFamilies = ["/classes", "/guides"];

    private static readonly HashSet<string> MarketingPaths = new(StringComparer.OrdinalIgnoreCase)
    {
        "/",
        "/pricing",
        "/partners",
        "/practitioners",
        "/bring-flowos",
        "/privacy",
        "/offer",
        "/refund-policy",
        "/terms",
        "/data-deletion",
        "/contacts",
        "/feedback",
    };

    public static AnalyticsRouteKind KindOf(string path)
    {
        if (IsMarketing(path))
            return AnalyticsRouteKind.Marketing;

        foreach (var prefix in UntaggedPrefixes)
        {
            if (StartsWithSegments(path, prefix))
                return AnalyticsRouteKind.None;
        }

        return AnalyticsRouteKind.App;
    }

    public static string RouteKindName(AnalyticsRouteKind kind) =>
        kind switch
        {
            AnalyticsRouteKind.Marketing => "marketing",
            AnalyticsRouteKind.App => "app",
            _ => "none",
        };

    public static bool IsMarketing(string path)
    {
        var value = path;
        if (string.IsNullOrEmpty(value))
            return true;

        if (MarketingPaths.Contains(value.Length > 1 ? value.TrimEnd('/') : value))
            return true;

        foreach (var family in MarketingFamilies)
        {
            if (StartsWithSegments(path, family))
                return true;
        }

        return false;
    }

    // The segment rule of ASP.NET's PathString.StartsWithSegments, kept here so the library needs no Microsoft.AspNetCore.App (net11 3.4): the prefix, then the end or a "/".
    private static bool StartsWithSegments(string path, string prefix) =>
        path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
        && (path.Length == prefix.Length || path[prefix.Length] == '/');
}
