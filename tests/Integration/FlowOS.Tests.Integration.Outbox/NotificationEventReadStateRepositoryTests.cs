// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

// #6279 — the bell counts EVENTS and reading one card reads every channel copy of it. Against a real
// Postgres because the count is a SQL DISTINCT over a composite and the mark is an ExecuteUpdate.
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class NotificationEventReadStateRepositoryTests : IClassFixture<OutboxFixture>
{
    private const string Template = "platform.subscription.trial_expired";

    private readonly OutboxFixture _db;

    public NotificationEventReadStateRepositoryTests(OutboxFixture db) => _db = db;

    private NotificationsDbContext Db() => new(new DbContextOptionsBuilder<NotificationsDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    private static NotificationRequest Row(TenantId tenant, NotificationChannel channel, string recipient, string correlation) =>
        NotificationRequest.Create(tenant, channel, Template, recipient, correlation, channelConfigured: true, duplicateRequest: false);

    private async Task SeedAsync(params NotificationRequest[] rows)
    {
        await using var db = Db();
        db.Notifications.AddRange(rows);
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task UnreadCount_CountsOneEventOnce_HoweverManyChannelsAndRefsCarriedIt_AndEachKeylessRowOnItsOwn()
    {
        var tenant = TenantId.New();
        var actor = $"actor:{Guid.NewGuid()}";
        var client = $"client:{Guid.NewGuid()}";
        var read = Row(tenant, NotificationChannel.Email, actor, "second");
        read.MarkRead(DateTimeOffset.UtcNow);
        await SeedAsync(
            Row(tenant, NotificationChannel.Telegram, actor, "first"),
            Row(tenant, NotificationChannel.Email, actor, "first"),
            Row(tenant, NotificationChannel.InApp, client, "first"),
            Row(tenant, NotificationChannel.InApp, actor, "second"),
            read,
            Row(tenant, NotificationChannel.InApp, actor, ""),
            Row(tenant, NotificationChannel.Email, actor, ""));

        await using var db = Db();
        var count = await new NotificationRepository(db).GetUnreadCountByRecipientRefsAsync([actor, client], CancellationToken.None);

        Assert.Equal(4, count);
    }

    [Fact]
    public async Task MarkById_ReadsEveryUnreadCopyOfTheEvent_WithinTheReadersRefsOnly()
    {
        var tenant = TenantId.New();
        var me = $"actor:{Guid.NewGuid()}";
        var someoneElse = $"actor:{Guid.NewGuid()}";
        var inApp = Row(tenant, NotificationChannel.InApp, me, "sub");
        var telegram = Row(tenant, NotificationChannel.Telegram, me, "sub");
        var email = Row(tenant, NotificationChannel.Email, me, "sub");
        var theirs = Row(tenant, NotificationChannel.InApp, someoneElse, "sub");
        var otherEvent = Row(tenant, NotificationChannel.InApp, me, "other");
        await SeedAsync(inApp, telegram, email, theirs, otherEvent);

        await using (var write = Db())
        {
            var marked = await new NotificationRepository(write).MarkReadByIdForRecipientRefsAsync(
                inApp.Id, [me], DateTimeOffset.UtcNow, CancellationToken.None);
            Assert.Equal(3, marked);
        }

        await using var read = Db();
        var state = await read.Notifications
            .Where(n => new[] { inApp.Id, telegram.Id, email.Id, theirs.Id, otherEvent.Id }.Contains(n.Id))
            .ToDictionaryAsync(n => n.Id, n => n.IsRead);
        Assert.True(state[inApp.Id] && state[telegram.Id] && state[email.Id]);
        Assert.False(state[theirs.Id]);
        Assert.False(state[otherEvent.Id]);
    }

    // The card's representative copy can already be read while a sibling is not — tapping it must still
    // read the sibling.
    [Fact]
    public async Task MarkById_OfAnAlreadyReadCopy_StillReadsItsUnreadSiblings()
    {
        var tenant = TenantId.New();
        var me = $"actor:{Guid.NewGuid()}";
        var inApp = Row(tenant, NotificationChannel.InApp, me, "sub");
        inApp.MarkRead(DateTimeOffset.UtcNow);
        var email = Row(tenant, NotificationChannel.Email, me, "sub");
        await SeedAsync(inApp, email);

        await using var write = Db();
        var marked = await new NotificationRepository(write).MarkReadByIdForRecipientRefsAsync(
            inApp.Id, [me], DateTimeOffset.UtcNow, CancellationToken.None);

        Assert.Equal(1, marked);
    }

    [Fact]
    public async Task MarkById_WithAnEmptyKey_ReadsThatRowAlone_AndAnIdNotTheReadersTouchesNothing()
    {
        var tenant = TenantId.New();
        var me = $"actor:{Guid.NewGuid()}";
        var keyless = Row(tenant, NotificationChannel.InApp, me, "");
        var otherKeyless = Row(tenant, NotificationChannel.Email, me, "");
        await SeedAsync(keyless, otherKeyless);

        await using (var write = Db())
        {
            var repository = new NotificationRepository(write);
            Assert.Equal(1, await repository.MarkReadByIdForRecipientRefsAsync(keyless.Id, [me], DateTimeOffset.UtcNow, CancellationToken.None));
            Assert.Equal(0, await repository.MarkReadByIdForRecipientRefsAsync(
                otherKeyless.Id, [$"actor:{Guid.NewGuid()}"], DateTimeOffset.UtcNow, CancellationToken.None));
        }

        await using var read = Db();
        Assert.False((await read.Notifications.SingleAsync(n => n.Id == otherKeyless.Id)).IsRead);
    }
}
