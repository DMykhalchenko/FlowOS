using FlowOS.Web.Geo;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Middleware;

// #3537 — the bounded cache, tested directly rather than only through the provider.
//
// The reason is a specific trap flagged in review (Zenbook): a .NET MemoryCache with a SizeLimit
// REQUIRES every entry to declare a Size, and a Set without one throws
// InvalidOperationException("Cache entry must specify a value for Size when SizeLimit is set"). So the
// very act of bounding the cache — the fix that was asked for — is what would break suggestions at
// runtime if the entry options were left as they were.
//
// The provider swallows exceptions by design (a geocoder must never fail the request), so that throw
// would surface as "suggestions silently stopped working", not as an error. It IS caught indirectly by
// the round-trip test in PhotonGeoSuggestionProviderTests, but only as a wrong CALL COUNT — a failure
// message about upstream calls, pointing nowhere near the cause. This test names it.
public sealed class GeoSuggestionCacheTests
{
    private static IReadOnlyList<GeoSuggestion> One() =>
        [new GeoSuggestion("photon-0", "Хрещатик, 1", "Київ", "Хрещатик, 1", "Київ", 50.45, 30.52)];

    [Fact]
    public void Set_SucceedsUnderASizeLimit_AndTheEntryIsReadableAgain()
    {
        using var cache = new GeoSuggestionCache();

        cache.Set("geo:photon:https://photon.komoot.io:хрещатик", One());

        Assert.True(cache.TryGet("geo:photon:https://photon.komoot.io:хрещатик", out var found));
        Assert.Equal("Хрещатик, 1", Assert.Single(found).Main);
    }

    [Fact]
    public void TryGet_OnAMiss_ReportsFalseAndAnEmptyList_NotNull()
    {
        using var cache = new GeoSuggestionCache();

        Assert.False(cache.TryGet("nothing-here", out var found));
        Assert.Empty(found);
    }

    // Keys are opaque strings, and two different upstreams must not collide — the guard that makes
    // switching Geo:Photon:BaseUrl take effect immediately rather than in six hours.
    [Fact]
    public void DifferentKeys_DoNotShareAnEntry()
    {
        using var cache = new GeoSuggestionCache();

        cache.Set("geo:photon:https://photon.komoot.io:хрещатик", One());

        Assert.False(cache.TryGet("geo:photon:https://geo.flowos.org:хрещатик", out _));
    }
}
