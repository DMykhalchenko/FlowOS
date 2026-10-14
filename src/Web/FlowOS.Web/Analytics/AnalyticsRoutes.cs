// SPDX-License-Identifier: Apache-2.0
using Microsoft.AspNetCore.Http;

namespace FlowOS.Web.Analytics;

/// <summary>
/// The routes where the GTM container and the cookie notice may appear (DEC-331, D40-A1/K1/K3):
/// the public marketing pages and the legal pages. Everywhere else — the app, <c>/s</c>, <c>/p</c>,
/// the guest booking and <c>/embed/*</c> — neither is rendered, so no third-party tag can run there.
/// </summary>
public static class AnalyticsRoutes
{
    private static readonly HashSet<string> MarketingPaths = new(StringComparer.OrdinalIgnoreCase)
    {
        "/",
        "/pricing",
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

    public static bool IsMarketing(PathString path)
    {
        var value = path.Value;
        if (string.IsNullOrEmpty(value))
            return true;

        return MarketingPaths.Contains(value.Length > 1 ? value.TrimEnd('/') : value);
    }
}
