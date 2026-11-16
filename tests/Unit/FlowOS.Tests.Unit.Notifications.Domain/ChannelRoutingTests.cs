using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Domain;

// DEC-265 (D22-R1…R5) — which channels a matter goes to, by its class of urgency and what the person has.
public sealed class ChannelRoutingTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 16, 12, 0, 0, TimeSpan.Zero);
    private static readonly NotificationChannel[] Telegram = [NotificationChannel.Telegram, NotificationChannel.Email];

    [Fact]
    public void AClassInFifteenMinutes_IsNow()
        => Assert.Equal(UrgencyClass.Now, ChannelRouting.Classify(Now, Now.AddMinutes(15), null));

    [Fact]
    public void AClassInSixteenMinutes_IsNotNow()
        => Assert.NotEqual(UrgencyClass.Now, ChannelRouting.Classify(Now, Now.AddMinutes(16), null));

    [Fact]
    public void TheNowWindowIsThePersonsOwnThreshold()
        => Assert.Equal(UrgencyClass.Now, ChannelRouting.Classify(Now, Now.AddMinutes(30), null, TimeSpan.FromMinutes(30)));

    [Fact]
    public void ADeadlineWithin24Hours_IsDeadline_AndLaterOrNoneIsInfo()
    {
        Assert.Equal(UrgencyClass.Deadline, ChannelRouting.Classify(Now, null, Now.AddHours(24)));
        Assert.Equal(UrgencyClass.Info, ChannelRouting.Classify(Now, null, Now.AddHours(25)));
        Assert.Equal(UrgencyClass.Info, ChannelRouting.Classify(Now, null, null));
    }

    [Fact]
    public void AnElapsedDeadline_IsNotDeadline()
        => Assert.Equal(UrgencyClass.Info, ChannelRouting.Classify(Now, null, Now.AddMinutes(-1)));

    [Fact]
    public void Now_IsLiveAndThenPushFirst()
    {
        var plan = ChannelRouting.Plan(UrgencyClass.Now, "x.y", hasPushDevice: true, Telegram);

        Assert.Equal([NotificationChannel.InApp], plan.Always);
        Assert.Equal([NotificationChannel.WebPush, NotificationChannel.Telegram, NotificationChannel.Email], plan.FirstOf);
    }

    [Fact]
    public void Deadline_IsPush_AndWithoutPushTheExternalChannelsInOrder()
    {
        var withPush = ChannelRouting.Plan(UrgencyClass.Deadline, "x.y", hasPushDevice: true, Telegram);
        var withoutPush = ChannelRouting.Plan(UrgencyClass.Deadline, "x.y", hasPushDevice: false, Telegram);

        Assert.Empty(withPush.Always);
        Assert.Equal(NotificationChannel.WebPush, withPush.FirstOf[0]);
        Assert.Equal([NotificationChannel.Telegram, NotificationChannel.Email], withoutPush.FirstOf);
    }

    [Fact]
    public void Info_IsInTheAppOnly_WhateverIsReachable()
    {
        var plan = ChannelRouting.Plan(UrgencyClass.Info, "x.y", hasPushDevice: true, Telegram);

        Assert.Equal([NotificationChannel.InApp], plan.Always);
        Assert.Empty(plan.FirstOf);
    }

    [Fact]
    public void ThePushIsFollowedByItsFallback_AndOnlyThen()
    {
        Assert.Equal(NotificationChannel.Telegram, ChannelRouting.Plan(UrgencyClass.Deadline, "x.y", true, Telegram).FallbackChannel);
        Assert.Null(ChannelRouting.Plan(UrgencyClass.Deadline, "x.y", false, Telegram).FallbackChannel);
        Assert.Null(ChannelRouting.Plan(UrgencyClass.Deadline, "x.y", true, []).FallbackChannel);
    }

    [Fact]
    public void TheReflectionPrompt_IsInfo_WhateverItsTiming_AndIsNeverPushed()
    {
        var plan = ChannelRouting.Plan(UrgencyClass.Now, "attendance.class.closed", hasPushDevice: true, Telegram);

        Assert.True(ChannelRouting.IsNeverPushed("attendance.class.closed"));
        Assert.Equal([NotificationChannel.InApp], plan.Always);
        Assert.Empty(plan.FirstOf);
    }

    [Fact]
    public void ExternalChannelsNeverCarryPushOrInAppTwice()
    {
        var plan = ChannelRouting.Plan(UrgencyClass.Deadline, "x.y", true, [NotificationChannel.WebPush, NotificationChannel.InApp, NotificationChannel.Messenger]);

        Assert.Equal([NotificationChannel.WebPush, NotificationChannel.Messenger], plan.FirstOf);
    }
}
