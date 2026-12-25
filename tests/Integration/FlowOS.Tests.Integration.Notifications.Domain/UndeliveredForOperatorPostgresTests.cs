// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using FlowOS.Modules.Notifications.Infrastructure.PlatformAdmin;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Notifications.Domain;

// DEC-305 (#7559) — «Не доставлено · 24 год» and the operator's actions over a real PostgreSQL: the migration adds the column,
// the query translates and keeps only what the operator can act on, a discard persists, and a retry that would sit beside a newer
// pending request for the same key is refused by the unique index as notification.duplicate_request.
[Trait("Category", "RequiresContainer")]
[Collection(NotificationsPostgresCollection.Name)]
public sealed class UndeliveredForOperatorPostgresTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);
    private static readonly PlatformActorId Operator = PlatformActorId.New();

    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"undelivered_for_operator_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);
        await using var ctx = new NotificationsDbContext(Options());
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<NotificationsDbContext> Options() =>
        new DbContextOptionsBuilder<NotificationsDbContext>().UseNpgsql(_connectionString).Options;

    private static NotificationRequest Request(TenantId? tenant, string recipient, string correlation, NotificationChannel channel = NotificationChannel.Email)
        => NotificationRequest.Create(
            tenant, channel, "booking.reminder", recipient, correlation, channelConfigured: true, duplicateRequest: false);

    private static NotificationRequest Failed(TenantId? tenant, DateTimeOffset failedAt, string? recipient = null, string? correlation = null)
    {
        var n = Request(tenant, recipient ?? "actor:" + Guid.NewGuid(), correlation ?? Guid.NewGuid().ToString("N"));
        n.MarkFailed("attempt-1", "email.mailbox_rejected", failedAt, willRetry: false);
        return n;
    }

    private async Task AddAsync(params NotificationRequest[] rows)
    {
        await using var db = new NotificationsDbContext(Options());
        db.Notifications.AddRange(rows);
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task TheList_KeepsFailedRowsOfTheWindow_NewestFirst_AndLeavesOutWhatTheOperatorCannotActOn()
    {
        var studio = TenantId.New();
        var older = Failed(studio, Now.AddHours(-5));
        var newer = Failed(null, Now.AddHours(-1));
        var outside = Failed(studio, Now.AddHours(-25));
        var discarded = Failed(studio, Now.AddHours(-2));
        discarded.DiscardByOperator(Operator, "reason", Now.AddHours(-2));
        var erased = Failed(studio, Now.AddHours(-3));
        Assert.True(erased.Anonymise());
        var sent = Request(studio, "actor:" + Guid.NewGuid(), Guid.NewGuid().ToString("N"));
        sent.MarkSent("attempt-1", "msg", Now.AddHours(-1));
        await AddAsync(older, newer, outside, discarded, erased, sent);

        await using var db = new NotificationsDbContext(Options());
        var rows = await new PlatformAdminNotificationRepository(db).ListUndeliveredAsync(Now.AddHours(-24), Now, 200, default);

        Assert.Equal([newer.Id.Value, older.Id.Value], rows.Select(r => r.Id));
        Assert.Null(rows[0].TenantId);
        Assert.Equal(studio.Value, rows[1].TenantId);
        Assert.Equal("email.mailbox_rejected", rows[1].FailureCode);
        Assert.Equal(1, rows[1].Attempts);
        Assert.False(rows[1].WillRetry);
    }

    // D34-D1: the channel cards count what was requested in the window and how it ended; a quiet channel answers with zeros. Create stamps
    // RequestedAtUtc from the real clock, so the window is open at both ends (time-and-clocks.md).
    [Fact]
    public async Task TheChannelWeek_CountsRequestsAndOutcomesPerChannel_AndNamesTheMostFrequentCause()
    {
        var studio = TenantId.New();
        static NotificationRequest Telegram(TenantId? t) => NotificationRequest.Create(
            t, NotificationChannel.Telegram, "booking.reminder", "actor:" + Guid.NewGuid(), Guid.NewGuid().ToString("N"), channelConfigured: true, duplicateRequest: false);
        var sent = Telegram(studio);
        sent.MarkSent("a1", "m1", Now);
        var blocked1 = Telegram(studio);
        blocked1.MarkFailed("a1", "telegram.bot_blocked", Now, willRetry: false);
        var blocked2 = Telegram(studio);
        blocked2.MarkFailed("a1", "telegram.bot_blocked", Now, willRetry: false);
        var other = Telegram(null);
        other.MarkFailed("a1", "telegram.chat_not_found", Now, willRetry: false);
        var retrying = Telegram(studio);
        retrying.MarkFailed("a1", "telegram.timeout", Now, willRetry: true);
        await AddAsync(sent, blocked1, blocked2, other, retrying);

        await using var db = new NotificationsDbContext(Options());
        var weeks = await new PlatformAdminNotificationRepository(db).CountChannelWeekAsync(
            [NotificationChannel.Telegram, NotificationChannel.WebPush], new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2200, 1, 1, 0, 0, 0, TimeSpan.Zero), default);

        var telegram = Assert.Single(weeks, w => w.Channel == NotificationChannel.Telegram);
        Assert.Equal(5, telegram.Requested);
        Assert.Equal(1, telegram.Delivered);
        Assert.Equal(3, telegram.FailedFinally);
        Assert.Equal("telegram.bot_blocked", telegram.MainFailureCode);
        Assert.Equal(0.25m, telegram.DeliveredShare);
        var push = Assert.Single(weeks, w => w.Channel == NotificationChannel.WebPush);
        Assert.Equal(0, push.Requested);
        Assert.Null(push.DeliveredShare);
    }

    [Fact]
    public async Task ADiscard_IsStored()
    {
        var row = Failed(TenantId.New(), Now.AddHours(-1));
        await AddAsync(row);

        await using (var db = new NotificationsDbContext(Options()))
        {
            var repository = new PlatformAdminNotificationRepository(db);
            var loaded = await repository.FindForOperatorAsync(row.Id, default);
            loaded!.DiscardByOperator(Operator, "Скринька не існує", Now);
            await repository.SaveChangesAsync(default);
        }

        await using var read = new NotificationsDbContext(Options());
        var stored = await read.Notifications.SingleAsync(n => n.Id == row.Id);
        Assert.Equal(Now, stored.DiscardedAtUtc);
        Assert.False(stored.WillRetry);
    }

    [Fact]
    public async Task ARetry_BesideANewerPendingRequestForTheSameKey_IsRefusedAsADuplicate()
    {
        var studio = TenantId.New();
        var recipient = "client:" + Guid.NewGuid();
        var failed = Failed(studio, Now.AddHours(-1), recipient, "slot:1");
        var pending = Request(studio, recipient, "slot:1");
        await AddAsync(failed);
        await AddAsync(pending);

        await using var db = new NotificationsDbContext(Options());
        var repository = new PlatformAdminNotificationRepository(db);
        var loaded = await repository.FindForOperatorAsync(failed.Id, default);
        loaded!.RetryByOperator(Operator, "reason", Now);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => repository.SaveChangesAsync(default));
        Assert.Equal("notification.duplicate_request", ex.Message);
    }
}
