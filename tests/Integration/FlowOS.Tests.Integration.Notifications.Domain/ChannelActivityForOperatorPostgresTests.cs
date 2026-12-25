// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using FlowOS.Modules.Notifications.Infrastructure.PlatformAdmin;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Notifications.Domain;

// DEC-321 (#7585) — the Telegram bot's row on /platform/integrations over a real PostgreSQL: the newest delivery or FINAL failure of the
// channel, across studios and studio-less requests, and its final failures inside the window. A failure with a retry coming is no failure yet.
[Trait("Category", "RequiresContainer")]
[Collection(NotificationsPostgresCollection.Name)]
public sealed class ChannelActivityForOperatorPostgresTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 9, 0, 0, TimeSpan.Zero);

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"channel_activity_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = new NotificationsDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<NotificationsDbContext> Options() =>
        new DbContextOptionsBuilder<NotificationsDbContext>().UseNpgsql(_connectionString).Options;

    private static NotificationRequest Request(TenantId? tenant, NotificationChannel channel) =>
        NotificationRequest.Create(tenant, channel, "booking.reminder", "actor:" + Guid.NewGuid(), Guid.NewGuid().ToString("N"),
            channelConfigured: true, duplicateRequest: false);

    private static NotificationRequest Sent(TenantId? tenant, NotificationChannel channel, DateTimeOffset at)
    {
        var n = Request(tenant, channel);
        n.MarkSent("attempt-1", "message-1", at);
        return n;
    }

    private static NotificationRequest Failed(TenantId? tenant, NotificationChannel channel, DateTimeOffset at, bool willRetry = false)
    {
        var n = Request(tenant, channel);
        n.MarkFailed("attempt-1", "telegram.chat_not_found", at, willRetry);
        return n;
    }

    private async Task AddAsync(params NotificationRequest[] rows)
    {
        await using var db = new NotificationsDbContext(Options());
        db.Notifications.AddRange(rows);
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task TheNewestEventAndTheFinalFailuresOfTheWindow_AcrossStudiosAndNone()
    {
        await AddAsync(
            Sent(TenantId.New(), NotificationChannel.Telegram, Now.AddHours(-5)),
            Failed(null, NotificationChannel.Telegram, Now.AddHours(-1)),
            Failed(TenantId.New(), NotificationChannel.Telegram, Now.AddHours(-3)),
            Failed(TenantId.New(), NotificationChannel.Telegram, Now.AddMinutes(-10), willRetry: true), // a retry is coming
            Failed(TenantId.New(), NotificationChannel.Telegram, Now.AddHours(-30)), // before the window
            Sent(TenantId.New(), NotificationChannel.Email, Now.AddMinutes(-1))); // another channel

        await using var db = new NotificationsDbContext(Options());
        var activity = await new PlatformAdminNotificationRepository(db)
            .GetChannelActivityAsync(NotificationChannel.Telegram, Now.AddHours(-24), CancellationToken.None);

        Assert.Equal(Now.AddHours(-1), activity.LastEventAtUtc);
        Assert.Equal(2, activity.FailuresInWindow);
    }

    [Fact]
    public async Task AChannelWithOnlyDeliveries_TakesItsNewestDelivery()
    {
        await AddAsync(
            Sent(TenantId.New(), NotificationChannel.Telegram, Now.AddHours(-5)),
            Sent(TenantId.New(), NotificationChannel.Telegram, Now.AddHours(-2)));

        await using var db = new NotificationsDbContext(Options());
        var activity = await new PlatformAdminNotificationRepository(db)
            .GetChannelActivityAsync(NotificationChannel.Telegram, Now.AddHours(-24), CancellationToken.None);

        Assert.Equal((Now.AddHours(-2), 0), (activity.LastEventAtUtc, activity.FailuresInWindow));
    }

    [Fact]
    public async Task AQuietChannel_HasNoEvent()
    {
        await using var db = new NotificationsDbContext(Options());
        var activity = await new PlatformAdminNotificationRepository(db)
            .GetChannelActivityAsync(NotificationChannel.Telegram, Now.AddHours(-24), CancellationToken.None);

        Assert.Equal((null, 0), (activity.LastEventAtUtc, activity.FailuresInWindow));
    }
}
