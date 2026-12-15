using FlowOS.Web.ContentHub;
using FlowOS.Web.LearningPaths;
using FlowOS.Web.Scheduling;

namespace FlowOS.Tests.Component;

// #8969 — the read of the space page that stands beneath a booking sheet is kept for a minute, per space, and never longer.
public sealed class StudioHomeBeneathCacheTests
{
    private static readonly IReadOnlyList<StudioContentPageLink> Pages = [new StudioContentPageLink("About", "/pages/x/about")];
    private static readonly IReadOnlyList<PublicPlanView> Plans = [];

    private static readonly StudioPublicHome Home = new("Demo Studio", "demo", null, null, null, null, [], [], []);

    [Fact]
    public void WhatWasRead_IsKeptForAMinute_PerSpace_AndNotTakenAway()
    {
        var clock = new MovableClock();
        var cache = new StudioHomeBeneathCache(clock);
        cache.PutHome("Demo", Home);
        cache.PutExtras("Demo", Pages, Plans);

        clock.Advance(TimeSpan.FromSeconds(59));

        Assert.True(cache.TryGetHome("demo", out var home));
        Assert.Same(Home, home);
        Assert.True(cache.TryGetHome("demo", out _));
        Assert.True(cache.TryGetExtras("demo", out var pages, out _));
        Assert.Single(pages);
        Assert.False(cache.TryGetHome("other", out _));
        Assert.False(cache.TryGetExtras("other", out _, out _));
    }

    [Fact]
    public void AfterAMinute_ItIsReadAgain()
    {
        var clock = new MovableClock();
        var cache = new StudioHomeBeneathCache(clock);
        cache.PutHome("demo", Home);
        cache.PutExtras("demo", Pages, Plans);

        clock.Advance(TimeSpan.FromSeconds(61));

        Assert.False(cache.TryGetHome("demo", out _));
        Assert.False(cache.TryGetExtras("demo", out _, out _));
    }

    private sealed class MovableClock : TimeProvider
    {
        private DateTimeOffset _now = new(2099, 5, 25, 12, 0, 0, TimeSpan.Zero);

        public void Advance(TimeSpan by) => _now += by;

        public override DateTimeOffset GetUtcNow() => _now;
    }
}
