using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Web.Components;
using Xunit;

namespace FlowOS.Tests.Component;

// #8764 layer 3/4 — the right value of «Сповіщення»: where a notification CAN reach the person, not a per-studio computation.
public sealed class AccountChannelsTests
{
    private static NotificationPreferenceDto Off(string type, NotificationChannel channel) =>
        new(Guid.NewGuid(), "actor:x", type, channel.ToString(), false);

    private static string Name(NotificationChannel c) => c.ToString();

    [Fact]
    public void Reachable_IsOnlyInApp_WhenNothingIsConnected() =>
        Assert.Equal([NotificationChannel.InApp], AccountChannels.Reachable(false, false, false, []));

    [Fact]
    public void Reachable_ListsEveryConnectedChannel_InAppFirst() =>
        Assert.Equal(
            [NotificationChannel.InApp, NotificationChannel.Telegram, NotificationChannel.Email, NotificationChannel.WebPush],
            AccountChannels.Reachable(true, true, true, []));

    [Fact]
    public void Reachable_DropsAChannelSwitchedOffForEveryOptOutableType()
    {
        var off = NotificationTaxonomy.RegisteredKeys
            .Where(k => NotificationTaxonomy.Classify(k).IsOptOutable)
            .Select(k => Off(k, NotificationChannel.Telegram))
            .ToArray();

        Assert.Equal([NotificationChannel.InApp], AccountChannels.Reachable(true, false, false, off));
    }

    [Fact]
    public void Reachable_KeepsAChannelSwitchedOffForOnlySomeTypes()
    {
        var one = NotificationTaxonomy.RegisteredKeys.First(k => NotificationTaxonomy.Classify(k).IsOptOutable);

        Assert.Contains(NotificationChannel.Telegram, AccountChannels.Reachable(true, false, false, [Off(one, NotificationChannel.Telegram)]));
    }

    [Theory]
    [InlineData(new[] { NotificationChannel.InApp }, "InApp")]
    [InlineData(new[] { NotificationChannel.InApp, NotificationChannel.Telegram }, "InApp · Telegram")]
    [InlineData(new[] { NotificationChannel.InApp, NotificationChannel.Telegram, NotificationChannel.Email }, "InApp · Telegram +1")]
    [InlineData(new[] { NotificationChannel.InApp, NotificationChannel.Telegram, NotificationChannel.Email, NotificationChannel.WebPush }, "InApp · Telegram +2")]
    public void Summary_NamesAtMostTwo_ThenCountsTheRest(NotificationChannel[] channels, string expected) =>
        Assert.Equal(expected, AccountChannels.Summary(channels, Name));

    [Fact]
    public void Summary_IsEmpty_WhenNothingIsReachable() =>
        Assert.Equal(string.Empty, AccountChannels.Summary([], Name));
}
