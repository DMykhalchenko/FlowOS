// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using FlowOS.Modules.Notifications.Infrastructure.PlatformAdmin;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Notifications.Domain;

/// <summary>#5988 — the cross-tenant grouping behind <c>/platform/notifications</c>'s failures section.</summary>
public sealed class PlatformAdminNotificationRepositoryTests
{
    private static NotificationsDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<NotificationsDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    private static NotificationRequest CreateFailed(
        TenantId tenant, NotificationChannel channel, string failureCode, DateTimeOffset failedAt)
    {
        var notification = NotificationRequest.Create(
            tenant, channel, "booking.confirmation", "client:1", $"booking:{Guid.NewGuid()}:x",
            channelConfigured: true, duplicateRequest: false);
        notification.MarkFailed("attempt-1", failureCode, failedAt, willRetry: false);
        return notification;
    }

    [Fact]
    public async Task GroupsFailuresByTenantChannelAndFailureCode_WithinTheWindow()
    {
        using var db = CreateDb();
        var tenant = TenantId.New();
        var now = DateTimeOffset.UtcNow;

        db.Notifications.Add(CreateFailed(tenant, NotificationChannel.Telegram, "chat_not_found", now.AddDays(-1)));
        db.Notifications.Add(CreateFailed(tenant, NotificationChannel.Telegram, "chat_not_found", now.AddDays(-2)));
        db.Notifications.Add(CreateFailed(tenant, NotificationChannel.Email, "smtp_timeout", now.AddDays(-3)));
        await db.SaveChangesAsync();

        var groups = await new PlatformAdminNotificationRepository(db)
            .ListFailureGroupsAsync(now.AddDays(-30), now, CancellationToken.None);

        Assert.Equal(2, groups.Count);
        var telegramGroup = Assert.Single(groups, g => g.Channel == NotificationChannel.Telegram);
        Assert.Equal(2, telegramGroup.Count);
        Assert.Equal("chat_not_found", telegramGroup.FailureCode);
        Assert.Equal(now.AddDays(-1), telegramGroup.LastFailedAtUtc);
    }

    [Fact]
    public async Task SpansEveryTenant_WithNoTenantPredicate()
    {
        using var db = CreateDb();
        var now = DateTimeOffset.UtcNow;
        db.Notifications.Add(CreateFailed(TenantId.New(), NotificationChannel.Telegram, "x", now));
        db.Notifications.Add(CreateFailed(TenantId.New(), NotificationChannel.Telegram, "x", now));
        await db.SaveChangesAsync();

        var groups = await new PlatformAdminNotificationRepository(db)
            .ListFailureGroupsAsync(now.AddDays(-30), now, CancellationToken.None);

        Assert.Equal(2, groups.Count);
        Assert.Equal(2, groups.Select(g => g.TenantId).Distinct().Count());
    }

    [Fact]
    public async Task ExcludesARowThatLaterSucceeded()
    {
        using var db = CreateDb();
        var tenant = TenantId.New();
        var now = DateTimeOffset.UtcNow;
        var notification = CreateFailed(tenant, NotificationChannel.Telegram, "chat_not_found", now.AddDays(-1));
        notification.MarkSent("attempt-2", "provider-message-1", now);
        db.Notifications.Add(notification);
        await db.SaveChangesAsync();

        var groups = await new PlatformAdminNotificationRepository(db)
            .ListFailureGroupsAsync(now.AddDays(-30), now, CancellationToken.None);

        Assert.Empty(groups);
    }

    // #6412 — the operator failure view exists to surface things the platform team must fix; a missing
    // address is neither, so an Undeliverable row must not inflate its counts the way it used to as Failed.
    [Fact]
    public async Task ExcludesAnUndeliverableRow()
    {
        using var db = CreateDb();
        var tenant = TenantId.New();
        var now = DateTimeOffset.UtcNow;
        var notification = NotificationRequest.Create(
            tenant, NotificationChannel.Email, "booking.confirmation", "client:1", $"booking:{Guid.NewGuid()}:x",
            channelConfigured: true, duplicateRequest: false);
        notification.MarkUndeliverable("attempt-1", "recipient_has_no_email", now.AddDays(-1));
        db.Notifications.Add(notification);
        await db.SaveChangesAsync();

        var groups = await new PlatformAdminNotificationRepository(db)
            .ListFailureGroupsAsync(now.AddDays(-30), now, CancellationToken.None);

        Assert.Empty(groups);
    }

    [Fact]
    public async Task ExcludesAFailureOutsideTheWindow()
    {
        using var db = CreateDb();
        var tenant = TenantId.New();
        var now = DateTimeOffset.UtcNow;
        db.Notifications.Add(CreateFailed(tenant, NotificationChannel.Telegram, "chat_not_found", now.AddDays(-45)));
        await db.SaveChangesAsync();

        var groups = await new PlatformAdminNotificationRepository(db)
            .ListFailureGroupsAsync(now.AddDays(-30), now, CancellationToken.None);

        Assert.Empty(groups);
    }

    // #7553 / D34-O2 — the week's delivery share: delivered over delivered plus FINAL failures. A failure with a retry coming is not an outcome,
    // an Undeliverable row is not a platform failure, and a request with no studio still counts (the share is the platform's, not a studio's).
    [Fact]
    public async Task DeliveryOutcomes_CountDeliveredAndFinalFailuresOfTheWindow()
    {
        using var db = CreateDb();
        var tenant = TenantId.New();
        var now = new DateTimeOffset(2026, 11, 26, 9, 0, 0, TimeSpan.Zero);

        var delivered = NewRequest(tenant);
        delivered.MarkSent("a-1", "provider-1", now.AddDays(-1));
        var deliveredEarlier = NewRequest(tenant);
        deliveredEarlier.MarkSent("a-1", "provider-2", now.AddDays(-9));
        var failedFinally = CreateFailed(tenant, NotificationChannel.Telegram, "chat_not_found", now.AddDays(-2));
        var failedWithRetry = NewRequest(tenant);
        failedWithRetry.MarkFailed("a-1", "smtp_timeout", now.AddDays(-2), willRetry: true);
        db.Notifications.AddRange(delivered, deliveredEarlier, failedFinally, failedWithRetry);
        await db.SaveChangesAsync();

        var outcomes = await new PlatformAdminNotificationRepository(db)
            .CountDeliveryOutcomesAsync(now.AddDays(-7), now, CancellationToken.None);

        Assert.Equal(1, outcomes.Delivered);
        Assert.Equal(1, outcomes.FailedFinally);
        Assert.Equal(0.5m, outcomes.DeliveredShare);
    }

    [Fact]
    public async Task DeliveryOutcomes_NothingInTheWindow_HasNoShare()
    {
        using var db = CreateDb();
        var now = new DateTimeOffset(2026, 11, 26, 9, 0, 0, TimeSpan.Zero);

        var outcomes = await new PlatformAdminNotificationRepository(db)
            .CountDeliveryOutcomesAsync(now.AddDays(-7), now, CancellationToken.None);

        Assert.Equal(0, outcomes.Delivered);
        Assert.Null(outcomes.DeliveredShare);
    }

    private static NotificationRequest NewRequest(TenantId tenant) =>
        NotificationRequest.Create(
            tenant, NotificationChannel.Email, "booking.confirmation", "client:1", $"booking:{Guid.NewGuid()}:x",
            channelConfigured: true, duplicateRequest: false);
}
