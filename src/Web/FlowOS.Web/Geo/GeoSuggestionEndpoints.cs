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
                return Results.Ok(Array.Empty<GeoSuggestion>());

            var suggestions = await provider.SuggestAsync(q ?? "", ct);
            return Results.Ok(suggestions);
        });

        return app;
    }
}
