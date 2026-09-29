// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Geo;

// #3537 — the geocoder call, moved from the browser to us. What this changes is not performance: the
// browser used to talk to komoot directly, so komoot received the end user's IP AND our Origin header
// (a `fetch` in cors mode always sends it, and no client-side option removes it — measured, #3533/#3538).
// Now komoot sees only our server. The disclosure that remains is the address text, sent by us.
//
// The cache is not an optimisation either, or not only: an autocomplete sends several partial forms of
// every address a user types, and the same handful of streets recur across a studio's staff. Serving a
// repeat from memory means it is never disclosed a second time, on top of staying inside komoot's
// fair-use limit — a limit we are now responsible for rather than one each browser hit independently.
public sealed class PhotonGeoSuggestionProvider(
    HttpClient httpClient,
    GeoSuggestionCache cache,
    IConfiguration configuration,
    ILogger<PhotonGeoSuggestionProvider> logger)
{
    private const int Limit = 5;
    private const int MinQueryLength = 3;

    private string BaseUrl =>
        configuration["Geo:Photon:BaseUrl"] is { Length: > 0 } configured ? configured : "https://photon.komoot.io";

    public async Task<IReadOnlyList<GeoSuggestion>> SuggestAsync(string query, CancellationToken ct)
    {
        var text = (query ?? "").Trim();
        if (text.Length < MinQueryLength) return [];

        var baseUrl = BaseUrl.TrimEnd('/');

        // Case- and whitespace-insensitive so "Хрещатик" and "хрещатик " share one entry — the upstream
        // treats them the same, and two cache entries would mean two disclosures of the same address.
        //
        // The UPSTREAM is part of the key (caught in review): without it, switching Geo:Photon:BaseUrl to
        // a self-hosted instance would keep serving the public instance's answers for up to six hours —
        // a config change that appears to have taken effect and has not.
        var cacheKey = $"geo:photon:{baseUrl}:{text.ToLowerInvariant()}";
        if (cache.TryGet(cacheKey, out var cached))
            return cached;

        var url = $"{baseUrl}/api?q={Uri.EscapeDataString(text)}&limit={Limit}";

        try
        {
            using var response = await httpClient.GetAsync(url, ct);
            if (!response.IsSuccessStatusCode)
            {
                // #3534 — say WHICH failure happened. A rate limit, an outage and an honest zero-match are
                // three different facts, and the caller returns the same empty list for all three; without
                // this line a diagnostician cannot tell them apart after the fact. The OWNER is still told
                // nothing, which stays correct: the field saves what was typed either way.
                logger.LogWarning("Photon suggestion request failed with {StatusCode} for a {Length}-character query",
                    (int)response.StatusCode, text.Length);
                return [];
            }

            var json = await response.Content.ReadAsStringAsync(ct);
            var suggestions = PhotonResponseMapper.Map(json, Limit);

            // Only a successful answer is cached — caching an outage would turn a transient failure into a
            // six-hour one, and an empty list is indistinguishable from a genuine no-match to the caller.
            cache.Set(cacheKey, suggestions);
            return suggestions;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // Untyped on purpose: enumerating exception types is what took the whole «Студія» tab down
            // before (#2708/#3529). A geocoder being unreachable must never be able to fail the request.
            // The query TEXT is never logged — it is the personal data this whole issue exists to contain.
            logger.LogWarning(ex, "Photon suggestion request threw for a {Length}-character query", text.Length);
            return [];
        }
    }

    // #6566 — the address line for a point the person picked on the map. Not cached: the key would be a
    // coordinate, which is the location data the caller has just chosen to disclose, and a repeat pick of
    // the identical point is not a pattern worth a six-hour entry. Failure returns null — the map pick
    // still stands as a coordinate, the address field is simply left as it was.
    public async Task<GeoSuggestion?> ReverseAsync(double latitude, double longitude, CancellationToken ct)
    {
        var url = FormattableString.Invariant(
            $"{BaseUrl.TrimEnd('/')}/reverse?lat={latitude}&lon={longitude}&limit=1");

        try
        {
            using var response = await httpClient.GetAsync(url, ct);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("Photon reverse request failed with {StatusCode}", (int)response.StatusCode);
                return null;
            }

            var json = await response.Content.ReadAsStringAsync(ct);
            return PhotonResponseMapper.Map(json, 1).FirstOrDefault();
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Photon reverse request threw");
            return null;
        }
    }
}
