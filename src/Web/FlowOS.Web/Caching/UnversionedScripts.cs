// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Caching;

// The two scripts the page runs that are linked by a plain path, so nothing in the URL changes when they do: the app-shell service worker
// (the browser asks for it by the URL it was registered under) and the Blazor loader. The edge in front of staging and production gives
// a response with no Cache-Control a four-hour lifetime (measured on staging, #9384: `max-age=14400`, a `HIT` with an `age` of ~1 hour on
// /_framework/blazor.web.js), so a runtime that changed in a deploy could keep being served as the old one for hours — a loader from one
// build against the circuit of another is the blank page #4752 describes. `no-cache` keeps them cacheable but makes every use revalidate
// against the origin's ETag, which is a 304 when nothing changed. Everything linked with `?v=` is not here: see VersionedAssetCacheControl.
public static class UnversionedScripts
{
    public static bool Matches(PathString path) =>
        path.Equals("/service-worker.js", StringComparison.OrdinalIgnoreCase)
        || path.Equals("/_framework/blazor.web.js", StringComparison.OrdinalIgnoreCase);
}
