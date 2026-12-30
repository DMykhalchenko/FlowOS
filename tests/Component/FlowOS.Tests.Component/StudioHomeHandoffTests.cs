using FlowOS.Web.ContentHub;
using FlowOS.Web.Scheduling;

namespace FlowOS.Tests.Component;

// #12499 — what the prerender read is handed to its own circuit once, so the first interactive render is the page already on screen instead of «Завантаження…».
public sealed class StudioHomeHandoffTests
{
    private static readonly PublicSpaceStatus Off = new("Prostir", null, null, null, null);
    private static readonly IReadOnlyList<StudioContentPageLink> Pages = [new StudioContentPageLink("About", "/pages/x/about")];

    [Fact]
    public void WhatThePrerenderRead_IsTakenOnce_ByTheCircuit()
    {
        var handoff = new StudioHomeHandoff(new MovableClock());
        handoff.Put("Demo", null, Off, Pages, []);

        Assert.True(handoff.TryTake("demo", out _, out var off, out var pages, out _));
        Assert.Equal(Off, off);
        Assert.Single(pages);
        Assert.False(handoff.TryTake("demo", out _, out _, out _, out _));
    }

    [Fact]
    public void ACircuitThatStartsLate_ReadsAgain()
    {
        var clock = new MovableClock();
        var handoff = new StudioHomeHandoff(clock);
        handoff.Put("demo", null, Off, Pages, []);

        clock.Advance(TimeSpan.FromMinutes(3));

        Assert.False(handoff.TryTake("demo", out _, out _, out _, out _));
    }

    [Fact]
    public void AnotherSlug_IsNotHandedOver()
    {
        var handoff = new StudioHomeHandoff(new MovableClock());
        handoff.Put("demo", null, Off, Pages, []);

        Assert.False(handoff.TryTake("other", out _, out _, out _, out _));
    }

    private sealed class MovableClock : TimeProvider
    {
        private DateTimeOffset _now = new(2099, 5, 25, 12, 0, 0, TimeSpan.Zero);

        public void Advance(TimeSpan by) => _now += by;

        public override DateTimeOffset GetUtcNow() => _now;
    }
}
