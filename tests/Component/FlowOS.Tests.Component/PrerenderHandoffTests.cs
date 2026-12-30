// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Public;
using Xunit;

namespace FlowOS.Tests.Component;

public sealed class PrerenderHandoffTests
{
    private sealed class MovableClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }

    [Fact]
    public void WhatOnePrerenderPut_IsTakenOnce_AndOnlyByItsKey()
    {
        var handoff = new PrerenderHandoff<string>(new MovableClock());
        var first = handoff.Put("first")!;
        var second = handoff.Put("second")!;

        Assert.NotEqual(first, second);
        Assert.False(handoff.TryTake("someone-else", out _));
        Assert.True(handoff.TryTake(second, out var value));
        Assert.Equal("second", value);
        Assert.False(handoff.TryTake(second, out _));
    }

    [Fact]
    public void AnEntryNobodyTookInTime_IsNotGivenOut()
    {
        var clock = new MovableClock();
        var handoff = new PrerenderHandoff<string>(clock);
        var key = handoff.Put("stale")!;

        clock.Now = clock.Now.AddMinutes(3);

        Assert.False(handoff.TryTake(key, out _));
    }
}
