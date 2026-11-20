// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Domain;

// #7477 — a closed banner stays closed until the next event: a countdown strip per class, an alarm card per episode.
public sealed class PlatformHiddenBannerTests
{
    private static readonly PlatformActorId Actor = new(Guid.Parse("33333333-4444-4555-8666-777777777777"));
    private static readonly DateTimeOffset Now = new(2026, 11, 20, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void CountdownStrip_IsKeyedByTheClassAlone()
    {
        var slot = Guid.NewGuid();

        var banner = PlatformHiddenBanner.Create(Actor, HiddenBannerKind.CountdownStrip, slot, alarmSinceUtc: null, Now);

        Assert.Equal(0, banner.EpisodeTicks);
        Assert.Equal(slot, banner.SlotId);
    }

    [Fact]
    public void AlarmCard_IsKeyedByTheClassAndTheMomentTheAlarmBegan()
    {
        var slot = Guid.NewGuid();
        var first = PlatformHiddenBanner.Create(Actor, HiddenBannerKind.AlarmCard, slot, Now.AddMinutes(-30), Now);
        var next = PlatformHiddenBanner.Create(Actor, HiddenBannerKind.AlarmCard, slot, Now.AddMinutes(-5), Now);

        Assert.NotEqual(first.EpisodeTicks, next.EpisodeTicks);
    }

    [Fact]
    public void AlarmCard_WithoutTheMomentTheAlarmBegan_IsRefused()
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => PlatformHiddenBanner.Create(Actor, HiddenBannerKind.AlarmCard, Guid.NewGuid(), alarmSinceUtc: null, Now));

        Assert.Equal("notifications.hidden_banner.alarm_episode_required", ex.Message);
    }

    [Fact]
    public void ABannerWithoutAClass_IsRefused()
    {
        var ex = Assert.Throws<InvalidOperationException>(
            () => PlatformHiddenBanner.Create(Actor, HiddenBannerKind.CountdownStrip, Guid.Empty, null, Now));

        Assert.Equal("notifications.hidden_banner.slot_required", ex.Message);
    }
}
