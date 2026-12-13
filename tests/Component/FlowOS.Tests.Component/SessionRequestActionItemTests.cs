// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.Events;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Notifications.ActionItems;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-X63l (#12147, layer 8) — how a request for a session stands in «Потребує дії»: its sheet, its verb and its sentence once closed.
public sealed class SessionRequestActionItemTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2099, 5, 25, 12, 0, 0, TimeSpan.Zero);

    private readonly NotificationsDbContext _notifications = new(
        new DbContextOptionsBuilder<NotificationsDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private readonly FixedTime _time = new(Now);
    private readonly PlatformActorId _teacher = PlatformActorId.New();

    public void Dispose() => _notifications.Dispose();

    private ActionItemRepository Items() => new(_notifications);

    private Task SendAsync<TEvent>(ActionItemOutboxHandler<TEvent> handler, TEvent domainEvent) =>
        handler.HandleAsync(OutboxMessage.For(TenantId.Platform, typeof(TEvent).FullName!, JsonSerializer.Serialize(domainEvent), Now), CancellationToken.None);

    private SessionInterestRequest Ask(PlatformActorId? teacher) => SessionInterestRequest.Seek(
        PlatformActorId.New(), teacher, new SeekWhen(SeekDays.Tuesday, PartsOfDay.Evening, null), SessionInterestRequest.DefaultFormat, null, null, Now);

    private Task OpenItemAsync(SessionInterestRequest request, bool seekOn = true)
    {
        var releases = Substitute.For<IReleaseFlagGate>();
        releases.IsEnabled(ReleaseFlags.RelationshipsSeek).Returns(seekOn);
        return SendAsync(
            new SessionRequestActionItemHandler(new CreateActionItemHandler(Items()), releases, _time),
            request.DomainEvents.OfType<SessionInterestRequested>().Single());
    }

    private Task<List<ActionItem>> AllAsync() => _notifications.ActionItems.AsNoTracking().ToListAsync();

    [Fact]
    public async Task AnAddressedRequest_OpensTheTeachersItem_WithNoTenantAndNoDeadline()
    {
        var request = Ask(_teacher);

        await OpenItemAsync(request);

        var item = Assert.Single(await AllAsync());
        Assert.Equal(ActionItemType.SessionRequest, item.Type);
        Assert.Equal(request.Id.Value, item.SubjectId);
        Assert.Null(item.TenantId);
        Assert.Null(item.DeadlineUtc);
        Assert.Contains(_teacher.Value.ToString(), item.RecipientRef);
    }

    // #12493 — a request that names a studio and no teacher is the studio's: one space item, shown to its people, closing with the request.
    [Fact]
    public async Task ARequestToAStudio_OpensTheStudiosItem()
    {
        var studio = new TenantId(Guid.NewGuid());
        var request = SessionInterestRequest.Seek(
            PlatformActorId.New(), null, new SeekWhen(SeekDays.Tuesday, PartsOfDay.Evening, null), SessionInterestRequest.DefaultFormat, null, studio, Now);

        await OpenItemAsync(request);

        var item = Assert.Single(await AllAsync());
        Assert.Equal(ActionItemType.SessionRequest, item.Type);
        Assert.Equal(request.Id.Value, item.SubjectId);
        Assert.Equal(ActionItemRecipient.ForSpace(studio).Value, item.RecipientRef);
    }

    [Fact]
    public async Task AnOpenRequest_OrOneWithTheFlagOff_OpensNothing()
    {
        await OpenItemAsync(Ask(null));
        await OpenItemAsync(Ask(_teacher), seekOn: false);

        Assert.Empty(await AllAsync());
    }

    [Fact]
    public async Task TheAnswer_ClosesTheItemAsDone()
    {
        var request = Ask(_teacher);
        await OpenItemAsync(request);
        request.Acknowledge(Now);

        await SendAsync(new SessionRequestAcknowledgedActionItemHandler(new ResolveActionItemsHandler(Items()), _time), request.DomainEvents.OfType<SessionInterestAcknowledged>().Single());

        Assert.Equal(ActionItemStatus.Done, Assert.Single(await AllAsync()).Status);
    }

    [Fact]
    public async Task AWithdrawnRequest_ClosesTheItemAsOneNobodyAnswered()
    {
        var request = Ask(_teacher);
        await OpenItemAsync(request);
        request.Withdraw(Now);

        await SendAsync(new SessionRequestWithdrawnActionItemHandler(new ResolveActionItemsHandler(Items()), _time), request.DomainEvents.OfType<SessionInterestWithdrawn>().Single());

        Assert.Equal(ActionItemStatus.Expired, Assert.Single(await AllAsync()).Status);
    }

    [Fact]
    public async Task ADeclinedRequest_ClosesTheItemAsDone()
    {
        var request = Ask(_teacher);
        await OpenItemAsync(request);
        request.Decline(Now);

        await SendAsync(new SessionRequestDeclinedActionItemHandler(new ResolveActionItemsHandler(Items()), _time), request.DomainEvents.OfType<SessionInterestDeclined>().Single());

        Assert.Equal(ActionItemStatus.Done, Assert.Single(await AllAsync()).Status);
    }

    // #12806 — the whole path of a studio's row: the request names a space and no teacher, the space's owner declines it, the stored item closes.
    [Fact]
    public async Task ARequestToAStudio_DeclinedByItsOwner_ClosesTheStoredItem()
    {
        var studio = new TenantId(Guid.NewGuid());
        var owner = PlatformActorId.New();
        var request = SessionInterestRequest.Seek(
            PlatformActorId.New(), null, new SeekWhen(SeekDays.Tuesday, PartsOfDay.Evening, null), SessionInterestRequest.DefaultFormat, null, studio, Now);
        await OpenItemAsync(request);
        var requests = Substitute.For<ISessionInterestRequestRepository>();
        requests.FindAsync(request.Id, Arg.Any<CancellationToken>()).Returns(request);
        var spaces = Substitute.For<ISpaceAuthority>();
        spaces.IsOwnerOrAdminAsync(owner, studio, Arg.Any<CancellationToken>()).Returns(true);

        await new DeclineSpaceSessionInterestHandler(requests, spaces, _time)
            .HandleAsync(new DeclineSpaceSessionInterestCommand(owner, request.Id), CancellationToken.None);
        await SendAsync(new SessionRequestDeclinedActionItemHandler(new ResolveActionItemsHandler(Items()), _time), request.DomainEvents.OfType<SessionInterestDeclined>().Single());

        Assert.Equal(RequestStatus.Declined, request.Status);
        Assert.Equal(ActionItemStatus.Done, Assert.Single(await AllAsync()).Status);
    }

    [Fact]
    public async Task AnExpiredRequest_ClosesTheItemAsOneNobodyAnswered()
    {
        var request = Ask(_teacher);
        await OpenItemAsync(request);
        request.Expire(Now.AddDays(31));

        await SendAsync(new SessionRequestExpiredActionItemHandler(new ResolveActionItemsHandler(Items()), _time), request.DomainEvents.OfType<SessionInterestExpired>().Single());

        Assert.Equal(ActionItemStatus.Expired, Assert.Single(await AllAsync()).Status);
    }

    private static ActionItemRow Row() => new(
        new ActionItemDto(Guid.NewGuid(), ActionItemType.SessionRequest, ActionItemSubjectKind.SessionInterestRequest, Guid.NewGuid(),
            null, DateTimeOffset.UnixEpoch, null, ActionItemStatus.Open, null, false, null),
        "Ірина Мороз · запит", null, WhenText: "вт, чт");

    [Fact]
    public void TheRow_OpensTheRequestsSheet()
    {
        Assert.Equal(ActionItemSheetKind.SessionRequest, ActionItemSheets.KindOf(Row()));
        Assert.True(Row().IsControl);
    }

    [Fact]
    public void TheRow_AsksForAReply_AndClosesAsAnswered()
    {
        Assert.Equal("Actual.Actions.Verb.Reply", ActionItemPresentation.VerbKey(Row().Item));
        Assert.Equal("MyNotifications.Action.DoneReply", ActionItemPresentation.DoneKey(Row().Item with { Status = ActionItemStatus.Done }));
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
