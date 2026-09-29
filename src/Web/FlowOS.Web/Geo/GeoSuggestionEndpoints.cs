// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Geo;

// #3537 — the browser's address-suggestion endpoint. It exists so the browser stops talking to a
// third-party geocoder directly (privacy-and-compliance.md → Third-Party Data Recipients, DEC-074).
//
// Authenticated, deliberately: an open geocoding proxy is an abuse surface we would be paying for in
// someone else's fair-use quota.
//
// It was also TENANT-scoped until #4081, on the reasoning that "the only surface that uses this is a
// studio owner editing their own settings". That premise expired in #3886 — which added a
// practitioner's own profile — and again here, where a STUDENT edits the city on their own profile.
// A student holds no tenant claim, so the gate answered `Forbid`, the browser followed the redirect,
// and geo-suggest.js parsed a sign-in PAGE as a suggestion list: an always-empty menu, indistinguishable
// from "your query matched nothing". Measured live per persona: student → redirect, practitioner and
// studio owner → 200.
//
// Dropping the tenant check costs no abuse control, because the tenant claim was never what provided it.
// The `geo-suggest` rate-limit policy partitions **per user** (SecurityExtensions.cs, #3537 — explicitly
// not per tenant), so every authenticated identity already carries its own 120/min bucket whether or not
// it belongs to a studio; and a tenant-holder could always abuse this endpoint exactly as effectively as
// anyone else. What tenancy actually gated was WHICH PEOPLE may use a feature, wearing the clothes of a
// security control — and the answer it gave ("studio staff only") stopped being the intended one two
// tasks ago. The endpoint returns no tenant-owned data: it is a passthrough to a public geocoder.
internal static class GeoSuggestionEndpoints
{
    internal static IEndpointRouteBuilder MapGeoSuggestionEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/geo")
            .RequireAuthorization();

        group.MapGet("/suggest", async (
            string? q,
            IConfiguration configuration,
            PhotonGeoSuggestionProvider provider,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            // The same switch the settings component reads. An unrecognised value serves nothing rather
            // than silently falling back to a provider the operator did not name — a typo must not send
            // every keystroke to a service nobody chose (#3529's rule, kept here now that we are the one
            // making the outbound call).
            var switchValue = configuration["Geo:SuggestionProvider"] is { Length: > 0 } configured
                ? configured
                : "photon";

            if (switchValue != "photon")
            {
                WarnUnservedProviderOnce(loggerFactory, switchValue);
                return Results.Ok(Array.Empty<GeoSuggestion>());
            }

            var suggestions = await provider.SuggestAsync(q ?? "", ct);
            return Results.Ok(suggestions);
        }).RequireRateLimiting("geo-suggest");

        // #6506 — the map-picker's tile source. See OsmTileProvider for why this exists (ADR-0011 img-src)
        // and geo-tile's own rate-limit policy for why the allowance is far above geo-suggest's: a single
        // map view fires a burst of tile requests on load and again on every pan/zoom, not one per keystroke.
        //
        // No server-side OutputCache here deliberately: this pipeline runs UseOutputCache() BEFORE
        // UseAuthorization() (Program.cs), so a cached response would bypass RequireAuthorization/
        // RequireRateLimiting on every hit after the first. A long client-side Cache-Control instead keeps
        // authorization on every request while still letting the SAME browser skip re-fetching a tile it
        // already has — the one thing a per-viewer picker actually needs.
        group.MapGet("/tile/{z:int}/{x:int}/{y:int}", async (
            int z,
            int x,
            int y,
            OsmTileProvider provider,
            HttpContext context,
            CancellationToken ct) =>
        {
            var tile = await provider.FetchAsync(z, x, y, ct);
            if (tile is null) return Results.NotFound();

            // A tile's content never changes for a given z/x/y (OSM redraws by replacing the whole map,
            // not a coordinate's tile), so a long-lived cache costs nothing in staleness.
            context.Response.Headers.CacheControl = "public, max-age=604800, immutable";
            return Results.File(tile.Value.Bytes, tile.Value.ContentType, lastModified: null, enableRangeProcessing: false);
        }).RequireRateLimiting("geo-tile");

        return app;
    }

    // #3534 — a value this endpoint cannot serve is answered with an empty list, which is byte-identical
    // to "your query matched nothing". A typo in Geo:SuggestionProvider therefore looks exactly like a
    // deliberate switch-off, and like a working provider with an unlucky query. Name the value that was
    // read, so the typo diagnoses itself.
    //
    // ONCE per distinct value, not per request: the condition is a static misconfiguration, so every
    // keystroke of every owner would repeat the same line and bury the rest of the log. "google" arrives
    // here legitimately — that provider is served in the browser by places-autocomplete.js and never
    // reaches this endpoint's proxy — so the message says what is and is not being served rather than
    // calling the value wrong.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, byte> WarnedProviders =
        new(StringComparer.Ordinal);

    private static void WarnUnservedProviderOnce(ILoggerFactory loggerFactory, string switchValue)
    {
        if (!WarnedProviders.TryAdd(switchValue, 0))
            return;

        loggerFactory
            .CreateLogger("FlowOS.Web.Geo.GeoSuggestionEndpoints")
            .LogWarning(
                "Geo:SuggestionProvider is {Provider}; /geo/suggest serves only 'photon', so this endpoint returns no suggestions. " +
                "'google' is expected here (it is served in the browser); any other value is a typo and the address menu is off.",
                switchValue);
    }
}
