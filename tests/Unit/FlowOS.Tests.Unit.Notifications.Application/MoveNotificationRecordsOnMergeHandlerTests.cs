// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Notifications.Application;

// #8686, DEC-137 §4 (amended): the retired account's ActionItems MOVE to the survivor, its PushSubscriptions are
// DROPPED, and NotificationRequest is left alone on purpose — so this step never reads it.
public sealed class MoveNotificationRecordsOnMergeHandlerTests
{
    private static readonly Guid SurvivorAccountId = Guid.NewGuid();
    private static readonly Guid RetiredAccountId = Guid.NewGuid();
    private static readonly string RetiredRef = $"actor:{RetiredAccountId}";
    private static readonly string SurvivorRef = $"actor:{SurvivorAccountId}";
    private static readonly DateTimeOffset Now = new(2026, 10, 29, 12, 0, 0, TimeSpan.Zero);

    private readonly IActionItemRepository _items = Substitute.For<IActionItemRepository>();
    private readonly IPushSubscriptionRepository _push = Substitute.For<IPushSubscriptionRepository>();
    private readonly MoveNotificationRecordsOnMergeHandler _handler;

    public MoveNotificationRecordsOnMergeHandlerTests()
    {
        _items.GetByRecipientAcrossTenantsAsync(RetiredRef, Arg.Any<CancellationToken>()).Returns((IReadOnlyList<ActionItem>)[]);
        _push.GetByActorAsync(PlatformActorId.From(RetiredAccountId), Arg.Any<CancellationToken>()).Returns((IReadOnlyList<PushSubscription>)[]);
        _handler = new MoveNotificationRecordsOnMergeHandler(_items, _push);
    }

    private Task RunAsync() =>
        _handler.HandleAsync(new MoveNotificationRecordsOnMergeCommand(SurvivorAccountId, RetiredAccountId), CancellationToken.None);

    private static ActionItem ItemOf(Guid account, TenantId? tenant, Guid subject, ActionItemType type = ActionItemType.MarkAttendance) =>
        ActionItem.Create(
            tenant, ActionItemRecipient.From(RecipientRef.ForActor(account)), type, ActionItemSubjectKind.Occurrence, subject, Now, Now);

    private static PushSubscription DeviceOf(Guid actor, string endpoint) =>
        PushSubscription.Register(PlatformActorId.From(actor), endpoint, "p256dh", "auth", device: null, Now);

    [Fact]
    public async Task Handle_NothingOnTheRetiredSide_IsANoOp()
    {
        await RunAsync();

        await _items.DidNotReceiveWithAnyArgs().RemoveAsync(default!, default);
        await _push.DidNotReceiveWithAnyArgs().RemoveAsync(default!, default);
        await _items.DidNotReceiveWithAnyArgs().SaveChangesAsync(default);
    }

    [Fact]
    public async Task Handle_RetiredItems_MoveToTheSurvivor_InEveryTenantAndInNone()
    {
        var inStudio = ItemOf(RetiredAccountId, TenantId.New(), Guid.NewGuid());
        var studioLess = ItemOf(RetiredAccountId, tenant: null, Guid.NewGuid());
        _items.GetByRecipientAcrossTenantsAsync(RetiredRef, Arg.Any<CancellationToken>()).Returns((IReadOnlyList<ActionItem>)[inStudio, studioLess]);

        await RunAsync();

        Assert.Equal(SurvivorRef, inStudio.RecipientRef);
        Assert.Equal(SurvivorRef, studioLess.RecipientRef);
        await _items.DidNotReceiveWithAnyArgs().RemoveAsync(default!, default);
        await _items.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_ClosedItemsMoveToo()
    {
        var done = ItemOf(RetiredAccountId, TenantId.New(), Guid.NewGuid());
        done.Resolve(Now);
        _items.GetByRecipientAcrossTenantsAsync(RetiredRef, Arg.Any<CancellationToken>()).Returns((IReadOnlyList<ActionItem>)[done]);

        await RunAsync();

        Assert.Equal(SurvivorRef, done.RecipientRef);
        Assert.Equal(ActionItemStatus.Done, done.Status);
    }

    // ux_action_items_recipient_type_subject is (tenant, recipient, type, subject kind, subject): moving a second
    // copy of the survivor's own item would violate it, and it is the same fact — the survivor's wins.
    [Fact]
    public async Task Handle_SurvivorAlreadyHoldsTheSameItem_DropsTheRetiredDuplicateInsteadOfMovingIt()
    {
        var tenant = TenantId.New();
        var subject = Guid.NewGuid();
        var duplicate = ItemOf(RetiredAccountId, tenant, subject);
        var survivors = ItemOf(SurvivorAccountId, tenant, subject);
        _items.GetByRecipientAcrossTenantsAsync(RetiredRef, Arg.Any<CancellationToken>()).Returns((IReadOnlyList<ActionItem>)[duplicate]);
        _items.FindAsync(tenant, SurvivorRef, ActionItemType.MarkAttendance, ActionItemSubjectKind.Occurrence, subject, Arg.Any<CancellationToken>())
            .Returns(survivors);

        await RunAsync();

        await _items.Received(1).RemoveAsync(duplicate, Arg.Any<CancellationToken>());
        Assert.Equal(RetiredRef, duplicate.RecipientRef);
        Assert.Equal(SurvivorRef, survivors.RecipientRef);
    }

    [Fact]
    public async Task Handle_TheSameSubjectInAnotherTenant_IsNotACollision()
    {
        var subject = Guid.NewGuid();
        var retired = ItemOf(RetiredAccountId, TenantId.New(), subject);
        _items.GetByRecipientAcrossTenantsAsync(RetiredRef, Arg.Any<CancellationToken>()).Returns((IReadOnlyList<ActionItem>)[retired]);

        await RunAsync();

        Assert.Equal(SurvivorRef, retired.RecipientRef);
        await _items.DidNotReceiveWithAnyArgs().RemoveAsync(default!, default);
    }

    [Fact]
    public async Task Handle_RetiredPushSubscriptions_AreDroppedAndTheSurvivorsAreNeverRead()
    {
        var retiredActor = PlatformActorId.From(RetiredAccountId);
        var phone = DeviceOf(RetiredAccountId, "https://push.example.com/phone");
        var laptop = DeviceOf(RetiredAccountId, "https://push.example.com/laptop");
        _push.GetByActorAsync(retiredActor, Arg.Any<CancellationToken>()).Returns((IReadOnlyList<PushSubscription>)[phone, laptop]);

        await RunAsync();

        await _push.Received(1).RemoveAsync(phone, Arg.Any<CancellationToken>());
        await _push.Received(1).RemoveAsync(laptop, Arg.Any<CancellationToken>());
        await _push.DidNotReceive().GetByActorAsync(PlatformActorId.From(SurvivorAccountId), Arg.Any<CancellationToken>());
        await _items.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // ADR-0015 delivers at least once: the second delivery finds nothing left on the retired side.
    [Fact]
    public async Task Handle_CalledTwice_SecondCallIsANoOp()
    {
        var item = ItemOf(RetiredAccountId, TenantId.New(), Guid.NewGuid());
        var device = DeviceOf(RetiredAccountId, "https://push.example.com/phone");
        _items.GetByRecipientAcrossTenantsAsync(RetiredRef, Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<ActionItem>)[item], (IReadOnlyList<ActionItem>)[]);
        _push.GetByActorAsync(PlatformActorId.From(RetiredAccountId), Arg.Any<CancellationToken>())
            .Returns((IReadOnlyList<PushSubscription>)[device], (IReadOnlyList<PushSubscription>)[]);

        await RunAsync();
        await RunAsync();

        await _push.Received(1).RemoveAsync(Arg.Any<PushSubscription>(), Arg.Any<CancellationToken>());
        await _items.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
        Assert.Equal(SurvivorRef, item.RecipientRef);
    }
}
