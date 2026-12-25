// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Notifications.Domain;

// #8129 — "told once per edit": the REAL RequestNotificationHandler over the REAL repositories on a real PostgreSQL, for the booking.terms_changed key and the correlation
// key the consumer builds ({bookingId}:{changeId}). Three things only a database can say: the in-app unique index refuses a replay of one edit; the e-mail dedup, which
// the unique index only covers while a row is still Requested, still refuses a replay once the first e-mail was SENT (the one-shot registration); and two EDITS of one
// class are not duplicates of each other.
[Trait("Category", "RequiresContainer")]
[Collection(NotificationsPostgresCollection.Name)]
public sealed class ClassTermsChangedDedupTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private const string TemplateKey = "booking.terms_changed";

    private readonly TenantId _studio = TenantId.New();
    private readonly string _client = $"client:{Guid.NewGuid()}";
    private readonly string _booking = Guid.NewGuid().ToString("N");
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"class_terms_changed_dedup_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = new NotificationsDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<NotificationsDbContext> Options() =>
        new DbContextOptionsBuilder<NotificationsDbContext>().UseNpgsql(_connectionString).Options;

    private static RequestNotificationHandler HandlerOver(NotificationsDbContext db) => new(
        new NotificationRepository(db),
        new NotificationPreferenceRepository(db),
        new PlatformNotificationPreferenceRepository(db),
        new QuietHoursRepository(db),
        new DigestPreferenceRepository(db),
        new TenantNotificationDefaultsRepository(db),
        TimeProvider.System);

    private async Task RequestAsync(string changeId, NotificationChannel channel)
    {
        await using var db = new NotificationsDbContext(Options());
        await HandlerOver(db).HandleAsync(
            new RequestNotificationCommand(_studio, channel, TemplateKey, _client, $"{_booking}:{changeId}", new Dictionary<string, string>()), CancellationToken.None);
    }

    private async Task<int> CountAsync()
    {
        await using var read = new NotificationsDbContext(Options());
        return await read.Notifications.CountAsync();
    }

    // A client with a linked account is addressed `client:` for in-app too: the inbox reads the actor's refs AND the linked client's (the one combination no other
    // handler used until this one), so the request must be storable and must dedup like any other.
    [Fact]
    public async Task AnInAppNoticeToAClientRef_IsStored_AndAReplayOfTheSameEdit_IsADuplicate()
    {
        await RequestAsync("edit-1", NotificationChannel.InApp);
        Assert.Equal(1, await CountAsync());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => RequestAsync("edit-1", NotificationChannel.InApp));

        Assert.Equal(DomainErrorCodes.Notification.DuplicateRequest, ex.Message);
        Assert.Equal(1, await CountAsync());
    }

    [Fact]
    public async Task TheEmail_IsStillADuplicate_AfterTheFirstOneWasSent()
    {
        await RequestAsync("edit-1", NotificationChannel.Email);
        await using (var db = new NotificationsDbContext(Options()))
        {
            var first = await db.Notifications.SingleAsync();
            first.MarkSent("attempt-1", "msg-1", DateTimeOffset.UtcNow);
            await db.SaveChangesAsync();
        }

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => RequestAsync("edit-1", NotificationChannel.Email));

        Assert.Equal(DomainErrorCodes.Notification.DuplicateRequest, ex.Message);
        Assert.Equal(1, await CountAsync());
    }

    [Fact]
    public async Task TwoEditsOfOneClass_AreNotDuplicatesOfEachOther_OnEitherChannel()
    {
        await RequestAsync("edit-1", NotificationChannel.InApp);
        await RequestAsync("edit-1", NotificationChannel.Email);

        await RequestAsync("edit-2", NotificationChannel.InApp);
        await RequestAsync("edit-2", NotificationChannel.Email);

        Assert.Equal(4, await CountAsync());   // the person is told once per edit, per channel
    }
}
