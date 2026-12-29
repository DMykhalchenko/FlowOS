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

    // D52-P11 (#10630) — a role's profile reminder is hidden for good: one episode, and never a stale row.
    [Theory]
    [InlineData(HiddenBannerKind.ProfileReminderStudent)]
    [InlineData(HiddenBannerKind.ProfileReminderTeacher)]
    [InlineData(HiddenBannerKind.ProfileReminderSpace)]
    public void AProfileReminder_IsKeyedByItsSubjectAlone_AndHiddenForGood(HiddenBannerKind kind)
    {
        var subject = Guid.NewGuid();

        var banner = PlatformHiddenBanner.Create(Actor, kind, subject, alarmSinceUtc: null, Now);

        Assert.Equal(0, banner.EpisodeTicks);
        Assert.Equal(subject, banner.SlotId);
        Assert.True(PlatformHiddenBanner.IsForGood(kind));
    }

    // D52-X109 (#13771) — a question after a booking answered once stays answered.
    [Theory]
    [InlineData(HiddenBannerKind.AfterBookingDiscipline)]
    [InlineData(HiddenBannerKind.AfterBookingTeacher)]
    [InlineData(HiddenBannerKind.AfterBookingSpace)]
    public void AnAnsweredAfterBookingQuestion_IsHiddenForGood(HiddenBannerKind kind) => Assert.True(PlatformHiddenBanner.IsForGood(kind));

    [Theory]
    [InlineData(HiddenBannerKind.CountdownStrip)]
    [InlineData(HiddenBannerKind.AlarmCard)]
    [InlineData(HiddenBannerKind.NextClass)]
    public void AClassBanner_IsNotHiddenForGood(HiddenBannerKind kind) => Assert.False(PlatformHiddenBanner.IsForGood(kind));

    // The kind is stored by ordinal: these numbers are in the database and must never move.
    [Fact]
    public void TheKinds_KeepTheirStoredNumbers()
    {
        Assert.Equal(0, (int)HiddenBannerKind.CountdownStrip);
        Assert.Equal(1, (int)HiddenBannerKind.AlarmCard);
        Assert.Equal(2, (int)HiddenBannerKind.ProfileReminderStudent);
        Assert.Equal(3, (int)HiddenBannerKind.ProfileReminderTeacher);
        Assert.Equal(4, (int)HiddenBannerKind.ProfileReminderSpace);
        Assert.Equal(5, (int)HiddenBannerKind.WaiterHint);
        Assert.Equal(6, (int)HiddenBannerKind.NextClass);
        Assert.Equal(7, (int)HiddenBannerKind.AfterBookingDiscipline);
        Assert.Equal(8, (int)HiddenBannerKind.AfterBookingTeacher);
        Assert.Equal(9, (int)HiddenBannerKind.AfterBookingSpace);
    }
}
