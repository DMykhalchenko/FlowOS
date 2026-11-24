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

    // D52-X30 (#11384): a message's row exists because it is the push to deliver, and the bell neither lists nor counts it — «Повідомлення» and the envelope are the entrance of messages.
    [Theory]
    [InlineData("conversations.message_received")]
    [InlineData("conversations.team_mention")]
    [InlineData("conversations.team_message")]
    public async Task TheBell_NeitherListsNorCounts_TheRowOfAMessage_ButStillSeesAnEventOfTheSamePerson(string messageTemplate)
    {
        var actor = $"actor:{Guid.NewGuid()}";
        var message = NotificationRequest.Create(
            TenantId.Platform, NotificationChannel.WebPush, messageTemplate, actor, Guid.NewGuid().ToString(), channelConfigured: true, duplicateRequest: false);
        var booking = Row(TenantId.New(), NotificationChannel.InApp, actor, "booking-1");
        await SeedAsync(message, booking);

        await using var db = Db();
        var repository = new NotificationRepository(db);
        var listed = await repository.GetByRecipientRefsAsync([actor], CancellationToken.None);
        var count = await repository.GetUnreadCountByRecipientRefsAsync([actor], CancellationToken.None);

        Assert.Equal([booking.Id], listed.Select(n => n.Id));
        Assert.Equal(1, count);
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

    // #8762 layer 11 — «Сховати» hides the whole event (every channel copy within the reader's refs), reads it, takes it off the list and out of the bell, and touches nothing that is not theirs.
    [Fact]
    public async Task HideById_HidesEveryCopyOfTheEvent_ReadsIt_AndLeavesTheListAndTheCountWithoutIt()
    {
        var at = new DateTimeOffset(2026, 11, 7, 10, 0, 0, TimeSpan.Zero);
        var tenant = TenantId.New();
        var me = $"actor:{Guid.NewGuid()}";
        var someoneElse = $"actor:{Guid.NewGuid()}";
        var inApp = Row(tenant, NotificationChannel.InApp, me, "sub");
        var email = Row(tenant, NotificationChannel.Email, me, "sub");
        var theirs = Row(tenant, NotificationChannel.InApp, someoneElse, "sub");
        var other = Row(tenant, NotificationChannel.InApp, me, "other");
        await SeedAsync(inApp, email, theirs, other);

        await using (var write = Db())
        {
            var repository = new NotificationRepository(write);
            Assert.Equal(2, await repository.HideByIdForRecipientRefsAsync(inApp.Id, [me], at, CancellationToken.None));
            Assert.Equal(0, await repository.HideByIdForRecipientRefsAsync(theirs.Id, [me], at, CancellationToken.None));
        }

        await using var read = Db();
        var repo = new NotificationRepository(read);
        var listed = (await repo.GetByRecipientRefsAsync([me], CancellationToken.None)).Select(n => n.Id).ToList();
        Assert.Equal([other.Id], listed);
        Assert.Equal(1, await repo.GetUnreadCountByRecipientRefsAsync([me], CancellationToken.None));
        var stored = await read.Notifications.SingleAsync(n => n.Id == email.Id);
        Assert.True(stored.IsRead);
        Assert.Equal(at, stored.HiddenAtUtc);
        Assert.Null((await read.Notifications.SingleAsync(n => n.Id == theirs.Id)).HiddenAtUtc);
    }
}
