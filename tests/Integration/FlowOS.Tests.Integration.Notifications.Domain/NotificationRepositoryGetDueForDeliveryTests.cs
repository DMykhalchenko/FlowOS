using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Notifications.Domain;

// #3862 — WillRetry is the dispatcher's own verdict at the moment of failure; a row it marked
// non-retryable must not be re-polled just because RetryCount is still under the ceiling.
public sealed class NotificationRepositoryGetDueForDeliveryTests
{
    private static NotificationsDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<NotificationsDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    private static NotificationRequest CreateFailedRequest(bool willRetry)
    {
        var notification = NotificationRequest.Create(
            TenantId.New(),
            NotificationChannel.Telegram,
            "booking.confirmation",
            "client:1",
            $"booking:{Guid.NewGuid()}:telegram",
            channelConfigured: true,
            duplicateRequest: false);

        notification.MarkFailed("attempt-1", "provider.timeout", DateTimeOffset.UtcNow, willRetry);
        return notification;
    }

    [Fact]
    public async Task Row_MarkedWillRetryFalse_IsNotReturnedEvenUnderTheRetryCeiling()
    {
        using var db = CreateDb();
        var repo = new NotificationRepository(db);
        db.Notifications.Add(CreateFailedRequest(willRetry: false));
        await db.SaveChangesAsync();

        var due = await repo.GetDueForDeliveryAsync(NotificationChannel.Telegram, maxRetryCount: 3, batchSize: 10, CancellationToken.None);

        Assert.Empty(due);
    }

    [Fact]
    public async Task Row_MarkedWillRetryTrue_IsReturnedWhileUnderTheRetryCeiling()
    {
        using var db = CreateDb();
        var repo = new NotificationRepository(db);
        var notification = CreateFailedRequest(willRetry: true);
        db.Notifications.Add(notification);
        await db.SaveChangesAsync();

        var due = await repo.GetDueForDeliveryAsync(NotificationChannel.Telegram, maxRetryCount: 3, batchSize: 10, CancellationToken.None);

        Assert.Equal(notification.Id, Assert.Single(due).Id);
    }

    [Fact]
    public async Task Row_MarkedWillRetryTrue_IsNotReturnedOnceTheRetryCeilingIsReached()
    {
        using var db = CreateDb();
        var repo = new NotificationRepository(db);
        db.Notifications.Add(CreateFailedRequest(willRetry: true));
        await db.SaveChangesAsync();

        var due = await repo.GetDueForDeliveryAsync(NotificationChannel.Telegram, maxRetryCount: 1, batchSize: 10, CancellationToken.None);

        Assert.Empty(due);
    }

    // #6412 — an Undeliverable row is never retried: nothing about a missing address changes with
    // time, so it must not come back due however generous the retry ceiling is.
    [Fact]
    public async Task Row_MarkedUndeliverable_IsNeverReturned()
    {
        using var db = CreateDb();
        var repo = new NotificationRepository(db);
        var notification = NotificationRequest.Create(
            TenantId.New(), NotificationChannel.Telegram, "booking.confirmation",
            "client:1", $"booking:{Guid.NewGuid()}:telegram", channelConfigured: true, duplicateRequest: false);
        notification.MarkUndeliverable("attempt-1", "notification.recipient_has_no_address", DateTimeOffset.UtcNow);
        db.Notifications.Add(notification);
        await db.SaveChangesAsync();

        var due = await repo.GetDueForDeliveryAsync(NotificationChannel.Telegram, maxRetryCount: 100, batchSize: 10, CancellationToken.None);

        Assert.Empty(due);
    }
}
