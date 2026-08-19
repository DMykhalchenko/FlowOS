// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Geo;
using FlowOS.Web.Geo;

namespace FlowOS.Web.Platform;

// #3521 — near-me discovery. Anonymous: the issue's own AC is "a student/prospect", and a prospect holds
// no session. Accepts a point two ways:
//   - `lat`+`lng` — browser geolocation, no geocoding call at all.
//   - `q` — free text, resolved to a point via the existing PhotonGeoSuggestionProvider (the same server-
//     side geocoder #3537 already proxies for address suggestions; its own cache/failure handling apply
//     unchanged). This endpoint calls the provider directly rather than routing through the authenticated
//     `/geo/suggest` proxy — that endpoint's auth gate exists for the studio-settings address form, not for
//     a public near-me search, and near-me needs no second geocoding mechanism to get the same answer.
// `radiusKm` is clamped, not rejected out of range — an honest default beats a 400 for a value nobody was
// asked to think about (no product-specified bounds exist yet; MinRadiusKm/MaxRadiusKm are a stated
// assumption, not a ruling).
internal static class NearbyStudiosEndpoints
{
    private const double DefaultRadiusKm = 10;
    private const double MinRadiusKm = 1;
    private const double MaxRadiusKm = 100;
    private const int DefaultTake = 20;

    internal static IEndpointRouteBuilder MapNearbyStudiosEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/studios").AllowAnonymous().RequireRateLimiting("anonymous");

        group.MapGet("/near", async (
            double? lat,
            double? lng,
            string? q,
            double? radiusKm,
            INearbyStudioDirectoryClient client,
            PhotonGeoSuggestionProvider geocoder,
            IConfiguration configuration,
            CancellationToken ct) =>
        {
            // Same switch /geo/suggest reads (GeoSuggestionEndpoints.cs) — an operator who sets
            // Geo:SuggestionProvider away from "photon" to stop outbound geocoding calls must not have
            // this endpoint keep making them for `q=` requests just because it calls the provider
            // directly instead of going through that endpoint's HTTP proxy.
            var suggestionProvider = configuration["Geo:SuggestionProvider"] is { Length: > 0 } configured
                ? configured
                : "photon";

            var point = await ResolvePointAsync(lat, lng, q, suggestionProvider, geocoder, ct).ConfigureAwait(false);
            if (point is null)
                return Results.BadRequest(new { error = "studios.near_me_point_required" });

            var radius = Math.Clamp(radiusKm ?? DefaultRadiusKm, MinRadiusKm, MaxRadiusKm);

            var studios = await client
                .GetNearbyListableStudiosAsync(point.Value, radius, DefaultTake, ct)
                .ConfigureAwait(false);

            // Coordinate-less tenants are excluded (never geocoded on demand), and that exclusion must be
            // visible, not silent (issue AC 2) — `radiusKm` is echoed back so the caller can render "N
            // studios within Xkm" rather than a bare list a visitor cannot reason about.
            return Results.Ok(new { items = studios, radiusKm = radius, count = studios.Count });
        });

        return app;
    }

    private static async Task<GeoCoordinates?> ResolvePointAsync(
        double? lat, double? lng, string? q, string suggestionProvider,
        PhotonGeoSuggestionProvider geocoder, CancellationToken ct)
    {
        if (lat.HasValue && lng.HasValue)
        {
            try
            {
                return GeoCoordinates.Create(lat.Value, lng.Value);
            }
            catch (InvalidOperationException)
            {
                return null;
            }
        }

        if (string.IsNullOrWhiteSpace(q) || suggestionProvider != "photon")
            return null;

        var suggestions = await geocoder.SuggestAsync(q, ct).ConfigureAwait(false);
        var first = suggestions.FirstOrDefault(s => s.Latitude.HasValue && s.Longitude.HasValue);
        return first is null ? null : GeoCoordinates.Create(first.Latitude!.Value, first.Longitude!.Value);
    }
}
