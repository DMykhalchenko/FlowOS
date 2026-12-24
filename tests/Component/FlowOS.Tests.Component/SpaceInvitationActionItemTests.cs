// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Domain.Access;
using FlowOS.Modules.Platform.Domain.Events;
using FlowOS.Web.Notifications.ActionItems;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Component;

// DEC-257 (#9859, board ActualAccessInvite) — «Доступ · Простір Дихання»: the invited person's item for the owner's invitation, and the two ends that close it. Through the real handlers and the real
// ActionItem repository, fed the payload exactly as the outbox stores it (the events the aggregate itself raised).
public sealed class SpaceInvitationActionItemTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2099, 5, 25, 12, 0, 0, TimeSpan.Zero);

    private readonly NotificationsDbContext _notifications = new(
        new DbContextOptionsBuilder<NotificationsDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private readonly FixedTime _time = new(Now);
    private readonly TenantId _space = TenantId.New();
    private readonly PlatformActorId _owner = PlatformActorId.New();
    private readonly PlatformActorId _invitee = PlatformActorId.New();
    private readonly SpaceMember _invitation;

    public SpaceInvitationActionItemTests()
    {
        _invitation = SpaceMember.InviteAdministrator(_space, _invitee, _owner, Now);
    }

    public void Dispose() => _notifications.Dispose();

    private ActionItemRepository Items() => new(_notifications);

    private Task SendAsync<TEvent>(ActionItemOutboxHandler<TEvent> handler, TEvent domainEvent) =>
        handler.HandleAsync(OutboxMessage.For(_space, typeof(TEvent).FullName!, JsonSerializer.Serialize(domainEvent), Now), CancellationToken.None);

    private Task OpenAsync() =>
        SendAsync(new SpaceAdministratorInvitedActionItemHandler(new CreateActionItemHandler(Items()), _time), _invitation.DomainEvents.OfType<SpaceAdministratorInvited>().Single());

    private Task<List<ActionItem>> AllAsync() => _notifications.ActionItems.AsNoTracking().ToListAsync();

    [Fact]
    public async Task AnInvitationOpensThePersonsItem_AboutTheMemberRow_InTheSpace_WithNoDeadline()
    {
        await OpenAsync();

        var item = Assert.Single(await AllAsync());
        Assert.Equal(ActionItemType.SpaceAccessInvitation, item.Type);
        Assert.Equal(ActionItemSubjectKind.SpaceMember, item.SubjectKind);
        Assert.Equal(_invitation.Id, item.SubjectId);
        Assert.Equal(_space, item.TenantId);
        Assert.Null(item.DeadlineUtc);
        Assert.Equal(ActionItemStatus.Open, item.Status);
        Assert.Contains(_invitee.Value.ToString(), item.RecipientRef);
    }

    [Fact]
    public async Task ARedeliveredOpeningNeverOpensASecondItem()
    {
        await OpenAsync();
        await OpenAsync();

        Assert.Single(await AllAsync());
    }

    [Fact]
    public async Task TheAcceptanceClosesTheItemAsDone()
    {
        await OpenAsync();
        _invitation.Accept(Now.AddHours(1));

        await SendAsync(new SpaceInvitationAcceptedActionItemHandler(new ResolveActionItemsHandler(Items()), _time), _invitation.DomainEvents.OfType<SpaceInvitationAccepted>().Single());

        Assert.Equal(ActionItemStatus.Done, Assert.Single(await AllAsync()).Status);
    }

    [Fact]
    public async Task TheOwnersWithdrawalClosesTheItemAsDone_AndOnlyThatInvitation()
    {
        await OpenAsync();
        var other = SpaceMember.InviteAdministrator(_space, PlatformActorId.New(), _owner, Now);
        await SendAsync(new SpaceAdministratorInvitedActionItemHandler(new CreateActionItemHandler(Items()), _time), other.DomainEvents.OfType<SpaceAdministratorInvited>().Single());
        _invitation.ClearDomainEvents();
        _invitation.Withdraw(Now.AddHours(1));

        await SendAsync(new SpaceInvitationWithdrawnActionItemHandler(new ResolveActionItemsHandler(Items()), _time), _invitation.DomainEvents.OfType<SpaceInvitationWithdrawn>().Single());

        var items = await AllAsync();
        Assert.Equal(ActionItemStatus.Done, items.Single(i => i.SubjectId == _invitation.Id).Status);
        Assert.Equal(ActionItemStatus.Open, items.Single(i => i.SubjectId == other.Id).Status);
    }

    // #13414 — the same administrator can be offered the space again after refusing it: the closed row must not swallow the new offer.
    [Fact]
    public async Task AnOwnershipOfferOpensItsRow_ARefusalClosesIt_AndALaterOfferOpensItAgain()
    {
        _invitation.Accept(Now);
        var create = new SpaceOwnershipOfferedActionItemHandler(new CreateActionItemHandler(Items()), _time);
        _invitation.OfferOwnership(_owner, Now);
        var first = _invitation.DomainEvents.OfType<SpaceOwnershipOffered>().Single();
        await SendAsync(create, first);
        _invitation.DeclineOwnership(Now.AddHours(1));
        await SendAsync(new SpaceOwnershipOfferDeclinedActionItemHandler(new ResolveActionItemsHandler(Items()), _time), _invitation.DomainEvents.OfType<SpaceOwnershipOfferDeclined>().Single());

        await SendAsync(create, first);
        Assert.Equal(ActionItemStatus.Done, Assert.Single(await AllAsync()).Status);

        _invitation.ClearDomainEvents();
        _invitation.OfferOwnership(_owner, Now.AddDays(1));
        await SendAsync(create, _invitation.DomainEvents.OfType<SpaceOwnershipOffered>().Single());

        var item = Assert.Single(await AllAsync());
        Assert.Equal(ActionItemType.SpaceOwnershipOffer, item.Type);
        Assert.Equal(ActionItemStatus.Open, item.Status);
    }

    [Fact]
    public void TheRowIsAKeyWithTheVerbOfAnAnswer_AndItsSheetIsTheInvitationOne()
    {
        var item = new ActionItemDto(Guid.NewGuid(), ActionItemType.SpaceAccessInvitation, ActionItemSubjectKind.SpaceMember, _invitation.Id, null, Now, null, ActionItemStatus.Open, null, false, _space.Value);
        var row = new ActionItemRow(item, "Доступ · Простір Дихання", null);

        Assert.Equal("key", ActionItemPresentation.Icon(ActionItemType.SpaceAccessInvitation));
        Assert.Equal("Actual.Actions.Verb.Reply", ActionItemPresentation.VerbKey(item));
        Assert.Equal(ActionItemSheetKind.SpaceInvitation, ActionItemSheets.KindOf(row));
        Assert.Equal(ActionItemSheetKind.None, ActionItemSheets.KindOf(row with { Item = item with { TenantId = null } }));
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
