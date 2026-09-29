// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Geo;

// #6506 — the map-picker's tile fetch, proxied through us for the same reason #3537 proxied address
// suggestions: ADR-0011 §3 keeps the CSP img-src directive 'self' data: for media non-extractability
// (MediaCspImgSrcGuardTests), so a <img>/Leaflet tile layer cannot point straight at
// tile.openstreetmap.org. Routing the fetch through our own origin keeps that directive untouched and
// gives OSM's tile usage policy a real identifying User-Agent instead of a flood of anonymous browsers.
public sealed class OsmTileProvider(HttpClient httpClient, ILogger<OsmTileProvider> logger)
{
    // a/b/c.tile.openstreetmap.org is OSM's own load-balanced trio; round-robin by tile coordinate so
    // repeat requests for the SAME tile keep hitting the same subdomain (browser/CDN cache friendliness),
    // rather than by request count, which would spread one tile's repeats across all three for no reason.
    private static readonly string[] Subdomains = ["a", "b", "c"];

    public async Task<(byte[] Bytes, string ContentType)?> FetchAsync(int z, int x, int y, CancellationToken ct)
    {
        if (!IsValidTile(z, x, y)) return null;

        var subdomain = Subdomains[(x + y) % Subdomains.Length];
        var url = $"https://{subdomain}.tile.openstreetmap.org/{z}/{x}/{y}.png";

        try
        {
            using var response = await httpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("OSM tile request failed with {StatusCode} for z={Z}", (int)response.StatusCode, z);
                return null;
            }

            var bytes = await response.Content.ReadAsByteArrayAsync(ct);
            var contentType = response.Content.Headers.ContentType?.MediaType is { Length: > 0 } ct2 ? ct2 : "image/png";
            return (bytes, contentType);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Untyped on purpose, same rule as PhotonGeoSuggestionProvider (#2708/#3529): an unreachable
            // tile host must cost the map picker one missing tile, never the request.
            logger.LogWarning(ex, "OSM tile request threw for z={Z}", z);
            return null;
        }
    }

    // Rejects an out-of-range z/x/y before it ever reaches OSM — not an abuse control (the endpoint is
    // already authenticated + rate-limited), but a tile address that cannot exist is a client bug worth
    // answering with 404 rather than forwarding as a query OSM will also refuse.
    private static bool IsValidTile(int z, int x, int y)
    {
        if (z is < 0 or > 19) return false;
        var size = 1 << z;
        return x >= 0 && x < size && y >= 0 && y < size;
    }
}
