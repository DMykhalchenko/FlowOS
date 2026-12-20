// SPDX-License-Identifier: Apache-2.0
using Microsoft.Extensions.Caching.Memory;

namespace FlowOS.Web.Components.Shared.Nebula;

/// <summary>
/// #4016 — the render cache for <c>FlowAvatar</c>'s procedural nebula. <c>Build()</c> is a pure function of
/// its inputs (deterministic since #4015), and there is one avatar per feed row, so the same Random walk —
/// up to 160 filament paths of ~30 points each, plus 11 haze circles — was recomputed identically on every
/// render. A hit returns the previously produced <see cref="NebulaRender"/> and runs no RNG at all.
/// </summary>
/// <remarks>
/// <para>
/// <b>Invalidation is content-addressed, not evented.</b> The key carries every input the builder reads, so a
/// changed input produces a DIFFERENT key and the stale entry can never be served — there is no window in
/// which a mastery increment, a discipline change or a rename shows the old nebula, and no subscriber to
/// forget to wire. The superseded entry is then garbage, which is what the size bound below is for.
/// </para>
/// <para>
/// <b>Owned here rather than taken from an application-wide cache</b>, following <c>GeoSuggestionCache</c>
/// (#3537): the shared cache has no <c>SizeLimit</c>, and avatars are the highest-cardinality thing this app
/// caches — one entry per person per rendered size. A dedicated instance keeps that pressure inside this
/// feature. Entries are sized by their <b>filament + haze count</b>, not counted flat: a 160-filament hero
/// entry costs ~30x a 5-filament feed-row one, and a flat count would let a page of heroes hold thirty times
/// the memory the limit claims to bound.
/// </para>
/// <para>
/// <b>Privacy.</b> The key holds the avatar's single initial, never a display name — see the key builder in
/// <c>FlowAvatar.razor</c>. That is what makes this instance safe to share across users within the process,
/// and it is the precondition to preserve if the cache is ever made distributed.
/// </para>
/// </remarks>
public sealed class FlowAvatarNebulaCache : IDisposable
{
    // ~30k filaments ≈ 20 MB of path strings at the observed ~700 bytes per filament `d`. Realistic
    // occupancy is far lower: icon-size avatars (the feed, the dominant traffic) hold 3-5 filaments each.
    private const int MaxFilaments = 30_000;
    private static readonly TimeSpan Ttl = TimeSpan.FromHours(12);

    private readonly MemoryCache _cache = new(new MemoryCacheOptions
    {
        SizeLimit = MaxFilaments,
        // Evict a fifth when full rather than the default trickle — same reasoning as GeoSuggestionCache:
        // this cache is refilled by ordinary page traffic, so a too-eager compaction thrashes against it.
        CompactionPercentage = 0.2
    });

    private long _hits;
    private long _misses;

    /// Cache hits since construction. Exposed because "a hit skips the Random walk" is otherwise unobservable
    /// from the rendered markup — the cached and freshly-computed nebulas are identical by design, so a test
    /// comparing markup alone would pass just as well with the cache deleted.
    public long Hits => Interlocked.Read(ref _hits);

    /// Cache misses since construction.
    public long Misses => Interlocked.Read(ref _misses);

    public NebulaRender GetOrBuild(string key, Func<NebulaRender> build)
    {
        if (_cache.TryGetValue(key, out NebulaRender? cached) && cached is not null)
        {
            Interlocked.Increment(ref _hits);
            return cached;
        }

        Interlocked.Increment(ref _misses);
        var built = build();
        _cache.Set(key, built, new MemoryCacheEntryOptions
        {
            Size = Math.Max(1, built.Filaments.Count + built.Haze.Count),
            AbsoluteExpirationRelativeToNow = Ttl
        });
        return built;
    }

    public void Dispose() => _cache.Dispose();
}
