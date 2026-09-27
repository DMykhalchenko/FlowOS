using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Notifications.Domain;

// #4133 — the digest worker recorded a transient send failure as WillRetry: true while this query
// selected `Status == Requested` only. So no query anywhere returned that row again: the flag was a
// promise nothing kept, and the notification sat marked "will retry" for good.
//
// The retry arm mirrors NotificationRepositoryGetDueForDeliveryTests clause for clause, because the two
// queries now answer the same question about the same rows — the digest ones are simply the rows that
// query excludes. Written as its own file next to that one rather than merged into it: they exercise
// different types, and a shared fixture would hide which of the two a failure is about.
public sealed class DigestDeliveryQueryGetDueTests
{
    private const int MaxRetryCount = 5;

    private static NotificationsDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<NotificationsDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options);

    private static NotificationRequest CreateDigestRequest() =>
        NotificationRequest.Create(
            TenantId.New(),
            NotificationChannel.Email,
            "booking.confirmed",
            $"actor:{Guid.NewGuid()}",
            $"corr:{Guid.NewGuid()}",
            channelConfigured: true,
            duplicateRequest: false,
            // The batch boundary must be in the PAST or the row is not due at all, and a test that got
            // this wrong would report an empty result for a reason unrelated to what it asserts.
            deferUntilUtc: DateTimeOffset.UtcNow.AddMinutes(-1),
            isDigest: true);

    private static async Task<IReadOnlyList<NotificationRequest>> DueAsync(NotificationsDbContext db) =>
        await new DigestDeliveryQuery(db).GetDueAsync(NotificationChannel.Email, MaxRetryCount, batchSize: 10, CancellationToken.None);

    [Fact]
    public async Task StillRequestedRow_IsReturned()
    {
        // The control the three retry facts below need: each of them is about which FAILED rows come
        // back, and all three are satisfied by a query that has stopped returning anything at all.
        using var db = CreateDb();
        var notification = CreateDigestRequest();
        db.Notifications.Add(notification);
        await db.SaveChangesAsync();

        Assert.Equal(notification.Id, Assert.Single(await DueAsync(db)).Id);
    }

    [Fact]
    public async Task Row_MarkedWillRetryTrue_IsReturnedWhileUnderTheRetryCeiling()
    {
        using var db = CreateDb();
        var notification = CreateDigestRequest();
        notification.MarkFailed("attempt-1", "smtp_transient", DateTimeOffset.UtcNow, willRetry: true);
        db.Notifications.Add(notification);
        await db.SaveChangesAsync();

        Assert.Equal(notification.Id, Assert.Single(await DueAsync(db)).Id);
    }

    [Fact]
    public async Task Row_MarkedWillRetryFalse_IsNotReturnedEvenUnderTheCeiling()
    {
        // The permanent-failure half of #4133 lands here: a row the digest marked non-retryable after an
        // InvalidOperationException must never come back, or the never-ending loop is simply relocated
        // from the Requested arm into this one.
        using var db = CreateDb();
        var notification = CreateDigestRequest();
        notification.MarkFailed("attempt-1", "notification.email_address_invalid", DateTimeOffset.UtcNow, willRetry: false);
        db.Notifications.Add(notification);
        await db.SaveChangesAsync();

        Assert.Empty(await DueAsync(db));
    }

    [Fact]
    public async Task Row_MarkedWillRetryTrue_StopsBeingReturnedAtTheRetryCeiling()
    {
        using var db = CreateDb();
        var notification = CreateDigestRequest();
        for (var attempt = 1; attempt <= MaxRetryCount; attempt++)
            notification.MarkFailed($"attempt-{attempt}", "smtp_transient", DateTimeOffset.UtcNow, willRetry: true);
        db.Notifications.Add(notification);
        await db.SaveChangesAsync();

        Assert.Empty(await DueAsync(db));
    }

    // #6412 — a digest group's "no address at all" outcome is Undeliverable, never retried: nothing
    // about a missing address changes with time.
    [Fact]
    public async Task Row_MarkedUndeliverable_IsNeverReturned()
    {
        using var db = CreateDb();
        var notification = CreateDigestRequest();
        notification.MarkUndeliverable("attempt-1", "recipient_has_no_email", DateTimeOffset.UtcNow);
        db.Notifications.Add(notification);
        await db.SaveChangesAsync();

        Assert.Empty(await DueAsync(db));
    }

    [Fact]
    public async Task NonDigestRow_IsNeverReturned()
    {
        // The other side of the split: the per-item worker owns these, and a digest query that swept them
        // up would send every ordinary email twice.
        using var db = CreateDb();
        db.Notifications.Add(NotificationRequest.Create(
            TenantId.New(), NotificationChannel.Email, "booking.confirmed",
            $"actor:{Guid.NewGuid()}", $"corr:{Guid.NewGuid()}",
            channelConfigured: true, duplicateRequest: false));
        await db.SaveChangesAsync();

        Assert.Empty(await DueAsync(db));
    }
}
