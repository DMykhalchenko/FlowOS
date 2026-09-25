// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

// #6257 — the feed's cell counters read and write the bell's own read-state. Against a real Postgres because
// the mark is an ExecuteUpdate (the in-memory provider cannot run one) and the route is lifted out of the
// jsonb parameter bag.
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class NotificationReadStateRepositoryTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;

    public NotificationReadStateRepositoryTests(OutboxFixture db) => _db = db;

    private NotificationsDbContext Db() => new(new DbContextOptionsBuilder<NotificationsDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    private static NotificationRequest Request(TenantId tenant, string recipient, string correlation, string? route = null) =>
        NotificationRequest.Create(
            tenant, NotificationChannel.InApp, "payment.host_received", recipient, correlation,
            channelConfigured: true, duplicateRequest: false,
            parameters: route is null ? null : new Dictionary<string, string> { [NotificationParameterKeys.TargetRoute] = route });

    [Fact]
    public async Task Unread_IsTheRecipientsUnreadRowsOfTheAskedTemplatesOnly_WithTheStoredRoute()
    {
        var tenant = TenantId.New();
        var me = $"actor:{Guid.NewGuid()}";
        var someoneElse = $"actor:{Guid.NewGuid()}";
        var mine = Request(tenant, me, "a", "/me/feed?group=bookings");
        var alreadyRead = Request(tenant, me, "b");
        alreadyRead.MarkRead(DateTimeOffset.UtcNow);

        await using (var db = Db())
        {
            var otherTemplate = NotificationRequest.Create(
                tenant, NotificationChannel.Email, "booking.confirmed", me, "d", channelConfigured: true, duplicateRequest: false);
            db.Notifications.AddRange(mine, alreadyRead, Request(tenant, someoneElse, "c"), otherTemplate);
            await db.SaveChangesAsync();
        }

        await using var read = Db();
        var unread = await new NotificationRepository(read).GetUnreadByRecipientRefsAsync([me], ["payment.host_received"], CancellationToken.None);

        var only = Assert.Single(unread);
        Assert.Equal(mine.Id.Value, only.Id);
        Assert.Equal(tenant.Value, only.TenantId);
        Assert.Equal("a", only.CorrelationKey);
        Assert.Equal("/me/feed?group=bookings", only.TargetRoute);
    }

    [Fact]
    public async Task MarkByIds_TouchesOnlyTheRecipientsOwnRows()
    {
        var tenant = TenantId.New();
        var me = $"actor:{Guid.NewGuid()}";
        var someoneElse = $"actor:{Guid.NewGuid()}";
        var mine = Request(tenant, me, "a");
        var theirs = Request(tenant, someoneElse, "b");

        await using (var db = Db())
        {
            db.Notifications.AddRange(mine, theirs);
            await db.SaveChangesAsync();
        }

        await using (var write = Db())
        {
            var marked = await new NotificationRepository(write).MarkReadByIdsForRecipientRefsAsync(
                [mine.Id, theirs.Id], [me], DateTimeOffset.UtcNow, CancellationToken.None);
            Assert.Equal(1, marked);
        }

        await using var read = Db();
        Assert.True((await read.Notifications.SingleAsync(n => n.Id == mine.Id)).IsRead);
        Assert.False((await read.Notifications.SingleAsync(n => n.Id == theirs.Id)).IsRead);
    }
}
