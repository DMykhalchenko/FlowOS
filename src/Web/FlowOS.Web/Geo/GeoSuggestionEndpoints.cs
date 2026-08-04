using System.Security.Claims;
using FlowOS.Web.Admin;

namespace FlowOS.Web.Geo;

// #3537 — the browser's address-suggestion endpoint. It exists so the browser stops talking to a
// third-party geocoder directly (privacy-and-compliance.md → Third-Party Data Recipients, DEC-074).
//
// Authenticated AND tenant-scoped, both deliberately: an open geocoding proxy is an abuse surface we
// would be paying for in someone else's fair-use quota, and the only surface that uses this is a studio
// owner editing their own settings. A caller with no tenant is refused rather than served anonymously.
internal static class GeoSuggestionEndpoints
{
    internal static IEndpointRouteBuilder MapGeoSuggestionEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/geo")
            .RequireAuthorization()
            .RequireRateLimiting("geo-suggest");

        group.MapGet("/suggest", async (
            string? q,
            ClaimsPrincipal user,
            IConfiguration configuration,
            PhotonGeoSuggestionProvider provider,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            if (!TenantIntegrationAdminEndpoints.TryGetTenantId(user, out _))
                return Results.Forbid();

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
        });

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
