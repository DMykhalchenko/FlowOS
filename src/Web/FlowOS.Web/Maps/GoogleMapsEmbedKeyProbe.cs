// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Maps;

// #4518 — an interface, not just the concrete class, purely for test doubles: the real implementation
// makes a live HTTP call to Google, which a component test must never depend on (flaky, network-bound,
// and defeats the point of a fast suite). Matches this codebase's convention for every other page-level
// dependency in StudioClassesPage (IPublicScheduleClient, etc.) — see FlowOSTestContext's Null* fakes.
public interface IGoogleMapsEmbedKeyProbe
{
    // Synchronous and never awaits network I/O itself (see GoogleMapsEmbedKeyProbe below for why) — the
    // page's own comment on the map section says "never blocks or slows the page", and a probe callers
    // must await would have violated that the first time the cache went stale.
    bool IsUsable(string apiKey, string refererOrigin);
}

// #4518 — the Maps Embed API iframe has no script onerror to hook (StudioClassesPage's own comment on
// MapEmbedUrl explains why), so a key that is CONFIGURED but REFUSED — restricted, disabled, revoked, or
// a fresh key mid-propagation like #4517 — passed the old "is a key configured" guard and shipped
// Google's own error box to a public visitor. This probes the SAME embed URL the page would render, from
// the server, with the SAME Referer a browser on this origin would send (the key is referrer-restricted —
// #4517's own repro needed a matching Referer to reproduce at all), and caches the verdict so the check
// costs one HTTP call per Ttl window rather than one per page render: the key is a single platform-wide
// value (owner ruling #3517), so one cached verdict is correct for every tenant's page.
//
// Stale-while-revalidate, not await-then-answer (caught in review): the first version awaited the probe
// inline from StudioClassesPage.OnParametersSetAsync, which meant every visitor within a stale window —
// worst case, every visitor for a full minute after a refusal, serialized behind one HttpClient call with
// a 5s timeout — paid a live round-trip to google.com just to render a page that has never depended on an
// external network call. IsUsable now always returns immediately: it answers from cache (optimistically
// "usable" before any probe has ever completed, matching the fail-safe direction ProbeAsync already uses
// for a network error) and, only when the cached verdict is stale, kicks off exactly one background
// refresh that updates the cache for the NEXT render rather than blocking this one.
public sealed class GoogleMapsEmbedKeyProbe(IHttpClientFactory httpClientFactory) : IGoogleMapsEmbedKeyProbe, IDisposable
{
    public const string HttpClientName = "GoogleMapsEmbedProbe";

    // A response this short cannot be the real embed page — #4517's own repro measured a refusal at 77
    // bytes, whatever the specific reason (bad key, referrer restriction, disabled API, rate limit, a
    // differently-worded rejection Google introduces later, ...). Checking "is the body large enough to
    // be the actual Maps bootstrap shell" instead of matching one English sentence is a fail-safe
    // (unknown/short ⇒ refused) rather than fail-open (unmatched text ⇒ usable) check.
    private const int MinUsableEmbedResponseLength = 1024;

    // Asymmetric on purpose: a working key is re-checked rarely (it is not expected to start failing),
    // but a refused key is re-checked often enough that fixing the platform config — #4517's own fix was
    // just propagation time — becomes visible within a minute rather than staying hidden behind a long
    // "still broken" cache entry.
    private static readonly TimeSpan UsableTtl = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan RefusedTtl = TimeSpan.FromMinutes(1);

    // Try-enter, never awaited: this is a "is a refresh already running" flag, not a queue. A burst of
    // concurrent stale reads must trigger exactly one background probe, not one per caller.
    private readonly SemaphoreSlim _refreshGate = new(1, 1);
    private (bool Usable, DateTimeOffset ExpiresAtUtc)? _cached;

    public void Dispose() => _refreshGate.Dispose();

    public bool IsUsable(string apiKey, string refererOrigin)
    {
        var cached = _cached;
        if (cached is null || cached.Value.ExpiresAtUtc <= DateTimeOffset.UtcNow)
            TriggerBackgroundRefresh(apiKey, refererOrigin);

        return cached?.Usable ?? true;
    }

    private void TriggerBackgroundRefresh(string apiKey, string refererOrigin)
    {
        if (!_refreshGate.Wait(0))
            return; // a refresh is already in flight — the caller gets the (possibly stale) cached verdict

        _ = Task.Run(async () =>
        {
            try
            {
                var usable = await ProbeAsync(apiKey, refererOrigin, CancellationToken.None);
                _cached = (usable, DateTimeOffset.UtcNow + (usable ? UsableTtl : RefusedTtl));
            }
            finally
            {
                _refreshGate.Release();
            }
        });
    }

    private async Task<bool> ProbeAsync(string apiKey, string refererOrigin, CancellationToken ct)
    {
        var url = $"https://www.google.com/maps/embed/v1/place?key={Uri.EscapeDataString(apiKey)}&q=Kyiv";

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Referrer = new Uri(refererOrigin);

            var client = httpClientFactory.CreateClient(HttpClientName);
            using var response = await client.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
                return false;

            var body = await response.Content.ReadAsStringAsync(ct);
            return body.Length >= MinUsableEmbedResponseLength;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            // A network failure reaching Google says nothing about whether the KEY works — treat it as
            // usable so a transient outage on Google's side doesn't hide a map that would otherwise
            // render fine, matching the direction the old presence-only guard already failed in.
            return true;
        }
    }
}
