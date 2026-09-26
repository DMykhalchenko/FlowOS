// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Application;

// #6279 — one event is one notification to its reader: a NotificationRequest is one row per channel, and
// the personal list used to render each row as its own card.
public sealed class NotificationEventsTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private const string Template = "platform.subscription.trial_expired";

    private static NotificationRequest Row(
        NotificationChannel channel, string correlation = "sub-1", string recipient = "actor:a",
        TenantId? tenant = null, string template = Template) =>
        NotificationRequest.Create(tenant ?? Tenant, channel, template, recipient, correlation,
            channelConfigured: true, duplicateRequest: false);

    [Fact]
    public void ThreeChannelCopiesOfOneEvent_AreOneCard_CarryingEveryDelivery()
    {
        var telegram = Row(NotificationChannel.Telegram);
        var email = Row(NotificationChannel.Email);
        var inApp = Row(NotificationChannel.InApp);

        var card = Assert.Single(NotificationEvents.Group([telegram, email, inApp]));

        Assert.Equal(inApp.Id.Value, card.Id);
        Assert.Equal(
            ["Email", "InApp", "Telegram"],
            card.AllDeliveries.Select(d => d.Channel).Order());
    }

    // The event is not keyed by RecipientRef: one person is addressed as actor: AND client:.
    [Fact]
    public void CopiesAddressedToTheSamePersonUnderDifferentRefs_AreStillOneEvent()
    {
        var cards = NotificationEvents.Group([
            Row(NotificationChannel.Telegram, recipient: "client:c"),
            Row(NotificationChannel.InApp, recipient: "actor:a"),
        ]);

        Assert.Single(cards);
    }

    [Fact]
    public void ACardIsUnreadWhileAnyCopyIsUnread()
    {
        var read = Row(NotificationChannel.InApp);
        read.MarkRead(DateTimeOffset.UtcNow);
        var unread = Row(NotificationChannel.Email);

        Assert.False(Assert.Single(NotificationEvents.Group([read, unread])).IsRead);

        unread.MarkRead(DateTimeOffset.UtcNow);
        Assert.True(Assert.Single(NotificationEvents.Group([read, unread])).IsRead);
    }

    [Fact]
    public void ACardIsDatedByItsNewestCopy()
    {
        var rows = new[] { Row(NotificationChannel.InApp), Row(NotificationChannel.Email), Row(NotificationChannel.Telegram) };

        var card = Assert.Single(NotificationEvents.Group(rows));

        Assert.Equal(rows.Max(r => r.RequestedAtUtc), card.RequestedAtUtc);
    }

    [Fact]
    public void WithoutAnInAppCopy_TheNewestCopyRepresentsTheCard()
    {
        var older = Row(NotificationChannel.Telegram);
        var newer = Row(NotificationChannel.Email);
        var newest = new[] { older, newer }.MaxBy(r => r.RequestedAtUtc)!;

        Assert.Equal(newest.Id.Value, Assert.Single(NotificationEvents.Group([older, newer])).Id);
    }

    // An empty key has no subject to share, so two keyless rows are two notifications, not one.
    [Fact]
    public void RowsWithAnEmptyCorrelationKey_EachStandAlone()
    {
        var cards = NotificationEvents.Group([
            Row(NotificationChannel.InApp, correlation: ""),
            Row(NotificationChannel.Email, correlation: ""),
        ]);

        Assert.Equal(2, cards.Count);
        Assert.All(cards, c => Assert.Single(c.AllDeliveries));
    }

    [Fact]
    public void ADifferentTenantTemplateOrKey_IsADifferentEvent()
    {
        var cards = NotificationEvents.Group([
            Row(NotificationChannel.InApp),
            Row(NotificationChannel.InApp, correlation: "sub-2"),
            Row(NotificationChannel.InApp, template: "booking.confirmed"),
            Row(NotificationChannel.InApp, tenant: TenantId.New()),
        ]);

        Assert.Equal(4, cards.Count);
    }
}
