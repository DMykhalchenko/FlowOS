// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

// #8686, DEC-137 §4 (amended by DEC-388) — against a real Postgres, where the unique key
// ux_action_items_recipient_type_subject (NULLS NOT DISTINCT) and the cross-tenant read are real.
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class MoveNotificationRecordsOnMergeHandlerTests : IClassFixture<OutboxFixture>
{
    private static readonly DateTimeOffset Now = new(2026, 10, 29, 12, 0, 0, TimeSpan.Zero);

    private readonly OutboxFixture _db;

    public MoveNotificationRecordsOnMergeHandlerTests(OutboxFixture db) => _db = db;

    private NotificationsDbContext Db() => new(new DbContextOptionsBuilder<NotificationsDbContext>()
        .UseNpgsql(_db.ConnectionString).Options);

    private static ActionItem ItemOf(PlatformActorId actor, TenantId? tenant, Guid subject) =>
        ActionItem.Create(
            tenant, ActionItemRecipient.From(RecipientRef.ForActor(actor.Value)), ActionItemType.MarkAttendance,
            ActionItemSubjectKind.Occurrence, subject, Now, Now);

    private static MoveNotificationRecordsOnMergeHandler HandlerOn(NotificationsDbContext db) =>
        new(new ActionItemRepository(db), new PushSubscriptionRepository(db));

    private static Task MergeAsync(NotificationsDbContext db, PlatformActorId survivor, PlatformActorId retired) =>
        HandlerOn(db).HandleAsync(new MoveNotificationRecordsOnMergeCommand(survivor.Value, retired.Value), CancellationToken.None);

    [Fact]
    public async Task RetiredItemsInTwoTenantsAndNone_AllMoveToTheSurvivor()
    {
        var survivor = PlatformActorId.New();
        var retired = PlatformActorId.New();
        var tenantA = TenantId.New();
        var tenantB = TenantId.New();

        await using (var seed = Db())
        {
            seed.ActionItems.Add(ItemOf(retired, tenantA, Guid.NewGuid()));
            seed.ActionItems.Add(ItemOf(retired, tenantB, Guid.NewGuid()));
            seed.ActionItems.Add(ItemOf(retired, tenant: null, Guid.NewGuid()));
            await seed.SaveChangesAsync();
        }

        await using (var write = Db())
            await MergeAsync(write, survivor, retired);

        await using var read = Db();
        Assert.False(await read.ActionItems.AnyAsync(a => a.RecipientRef == $"actor:{retired}"));
        Assert.Equal(3, await read.ActionItems.CountAsync(a => a.RecipientRef == $"actor:{survivor}"));
    }

    // Both hold the same (tenant, type, subject): moving the retired one would violate the unique key, and
    // the survivor's own item is the same fact. Studio-less (NULL tenant) is the case NULLS NOT DISTINCT is for.
    [Fact]
    public async Task BothHoldTheSameItem_RetiredDuplicateIsRemoved_InAStudioAndWithNoStudio()
    {
        var survivor = PlatformActorId.New();
        var retired = PlatformActorId.New();
        var tenant = TenantId.New();
        var inStudio = Guid.NewGuid();
        var studioLess = Guid.NewGuid();

        await using (var seed = Db())
        {
            seed.ActionItems.Add(ItemOf(survivor, tenant, inStudio));
            seed.ActionItems.Add(ItemOf(retired, tenant, inStudio));
            seed.ActionItems.Add(ItemOf(survivor, tenant: null, studioLess));
            seed.ActionItems.Add(ItemOf(retired, tenant: null, studioLess));
            await seed.SaveChangesAsync();
        }

        await using (var write = Db())
            await MergeAsync(write, survivor, retired);

        await using var read = Db();
        Assert.False(await read.ActionItems.AnyAsync(a => a.RecipientRef == $"actor:{retired}"));
        Assert.Equal(2, await read.ActionItems.CountAsync(a => a.RecipientRef == $"actor:{survivor}"));
    }

    [Fact]
    public async Task RetiredPushSubscriptionsAreDropped_SurvivorsAreKept()
    {
        var survivor = PlatformActorId.New();
        var retired = PlatformActorId.New();
        var survivorEndpoint = $"https://push.example.com/{Guid.NewGuid()}";

        await using (var seed = Db())
        {
            seed.PushSubscriptions.Add(PushSubscription.Register(retired, $"https://push.example.com/{Guid.NewGuid()}", "p", "a", null, Now));
            seed.PushSubscriptions.Add(PushSubscription.Register(retired, $"https://push.example.com/{Guid.NewGuid()}", "p", "a", null, Now));
            seed.PushSubscriptions.Add(PushSubscription.Register(survivor, survivorEndpoint, "p", "a", null, Now));
            await seed.SaveChangesAsync();
        }

        await using (var write = Db())
            await MergeAsync(write, survivor, retired);

        await using var read = Db();
        Assert.False(await read.PushSubscriptions.AnyAsync(s => s.ActorId == retired));
        Assert.True(await read.PushSubscriptions.AnyAsync(s => s.ActorId == survivor && s.Endpoint == survivorEndpoint));
    }

    [Fact]
    public async Task CalledTwiceAgainstRealDatabase_SecondCallIsANoOp()
    {
        var survivor = PlatformActorId.New();
        var retired = PlatformActorId.New();

        await using (var seed = Db())
        {
            seed.ActionItems.Add(ItemOf(retired, TenantId.New(), Guid.NewGuid()));
            seed.PushSubscriptions.Add(PushSubscription.Register(retired, $"https://push.example.com/{Guid.NewGuid()}", "p", "a", null, Now));
            await seed.SaveChangesAsync();
        }

        await using (var first = Db())
            await MergeAsync(first, survivor, retired);
        await using (var second = Db())
            await MergeAsync(second, survivor, retired);

        await using var read = Db();
        Assert.Equal(1, await read.ActionItems.CountAsync(a => a.RecipientRef == $"actor:{survivor}"));
        Assert.False(await read.PushSubscriptions.AnyAsync(s => s.ActorId == retired));
    }
}
