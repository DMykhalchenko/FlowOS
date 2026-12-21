// SPDX-License-Identifier: Apache-2.0
using Microsoft.Extensions.Caching.Memory;

namespace FlowOS.Web.Geo;

// #3537 — a cache OWNED by the suggestion path rather than the application-wide IMemoryCache, caught in
// review (Zenbook). The shared cache has no SizeLimit, and this is the one consumer whose keys come
// straight from user input: a burst of typing would evict whatever else the app is holding, quietly and
// with no upper bound. A dedicated instance with its own limit keeps that pressure inside this feature.
//
// Entries are counted, not sized in bytes: every entry here is one short query string plus at most five
// suggestions, so a flat count is an honest proxy and needs no per-entry accounting to stay truthful.
public sealed class GeoSuggestionCache : IDisposable
{
    private const int MaxEntries = 5_000;
    private static readonly TimeSpan Ttl = TimeSpan.FromHours(6);

    private readonly MemoryCache _cache = new(new MemoryCacheOptions
    {
        SizeLimit = MaxEntries,
        // Evict a fifth when full rather than the default trickle: this cache is refilled by typing, so
        // a too-eager compaction would thrash against the very traffic it exists to absorb.
        CompactionPercentage = 0.2
    });

    public bool TryGet(string key, out IReadOnlyList<GeoSuggestion> value)
    {
        if (_cache.TryGetValue(key, out IReadOnlyList<GeoSuggestion>? cached) && cached is not null)
        {
            value = cached;
            return true;
        }

        value = [];
        return false;
    }

    public void Set(string key, IReadOnlyList<GeoSuggestion> value) =>
        _cache.Set(key, value, new MemoryCacheEntryOptions { Size = 1, AbsoluteExpirationRelativeToNow = Ttl });

    public void Dispose() => _cache.Dispose();
}
