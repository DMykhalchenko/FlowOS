// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Notifications.Domain;

// #5719 — a sent reminder resent on the very next sweep. Root cause: ExistsForCorrelationAsync's dispatched-
// channel rule ("only a still-Requested row counts as a duplicate — a terminal Sent/Failed row must not
// permanently block a later, deliberate resend") is right for a caller that decides itself when a resend is
// due, and wrong for the three reminder sweepers (#5623/#5624/#5625), which have no reminder state of their
// own and rely on this check as their ONLY idempotency record. These tests pin both halves: the general
// resend semantics other callers depend on (unchanged), and the one-shot exception the sweepers need.
public sealed class NotificationRepositoryExistsForCorrelationTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private const string RecipientRef = "actor:11111111-1111-1111-1111-111111111111";
    private const string CorrelationKey = "booking:1";

    private static NotificationsDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<NotificationsDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    private static NotificationRequest CreateRequest(string templateKey, NotificationChannel channel) =>
        NotificationRequest.Create(
            Tenant, channel, templateKey, RecipientRef, CorrelationKey,
            channelConfigured: true, duplicateRequest: false);

    [Fact]
    public async Task OrdinaryTemplate_SentRow_IsNotADuplicate_ResendIsAllowed()
    {
        using var db = CreateDb();
        var repo = new NotificationRepository(db);
        var notification = CreateRequest("booking.confirmed", NotificationChannel.Email);
        notification.MarkSent("attempt-1", "msg-1", DateTimeOffset.UtcNow);
        db.Notifications.Add(notification);
        await db.SaveChangesAsync();

        var exists = await repo.ExistsForCorrelationAsync(
            Tenant, RecipientRef, CorrelationKey, NotificationChannel.Email, "booking.confirmed", CancellationToken.None);

        Assert.False(exists);
    }

    [Fact]
    public async Task OrdinaryTemplate_StillRequestedRow_IsADuplicate()
    {
        using var db = CreateDb();
        var repo = new NotificationRepository(db);
        db.Notifications.Add(CreateRequest("booking.confirmed", NotificationChannel.Email));
        await db.SaveChangesAsync();

        var exists = await repo.ExistsForCorrelationAsync(
            Tenant, RecipientRef, CorrelationKey, NotificationChannel.Email, "booking.confirmed", CancellationToken.None);

        Assert.True(exists);
    }

    [Theory]
    [InlineData("booking.reminder.upcoming")]
    [InlineData("attendance.occurrence_needs_closing")]
    [InlineData("attendance.occurrence_needs_closing_escalation")]
    [InlineData("payment.client_checkout_abandoned")]
    [InlineData("payment.client_checkout_abandoned_final")]
    [InlineData("booking.terms_changed")]   // #8129: a replay of the outbox message after the first e-mail was SENT must not send a second
    [InlineData("platform.subscription.card_missing")]   // #12093: swept hourly for three days; without this the e-mail went out every hour
    public async Task OneShotReminderTemplate_SentRow_IsStillADuplicate(string templateKey)
    {
        using var db = CreateDb();
        var repo = new NotificationRepository(db);
        var notification = CreateRequest(templateKey, NotificationChannel.Email);
        notification.MarkSent("attempt-1", "msg-1", DateTimeOffset.UtcNow);
        db.Notifications.Add(notification);
        await db.SaveChangesAsync();

        var exists = await repo.ExistsForCorrelationAsync(
            Tenant, RecipientRef, CorrelationKey, NotificationChannel.Email, templateKey, CancellationToken.None);

        Assert.True(exists);
    }

    [Fact]
    public async Task OneShotReminderTemplate_FailedRow_IsStillADuplicate()
    {
        using var db = CreateDb();
        var repo = new NotificationRepository(db);
        var notification = CreateRequest("booking.reminder.upcoming", NotificationChannel.Email);
        notification.MarkFailed("attempt-1", "provider.timeout", DateTimeOffset.UtcNow, willRetry: false);
        db.Notifications.Add(notification);
        await db.SaveChangesAsync();

        var exists = await repo.ExistsForCorrelationAsync(
            Tenant, RecipientRef, CorrelationKey, NotificationChannel.Email, "booking.reminder.upcoming", CancellationToken.None);

        Assert.True(exists);
    }
}
