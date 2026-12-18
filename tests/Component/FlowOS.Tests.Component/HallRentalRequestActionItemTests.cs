// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.Events;
using FlowOS.Modules.Leasing.Domain.HostLeases;
using FlowOS.Modules.Leasing.Domain.Rentals;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using FlowOS.Web.Notifications.ActionItems;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// D18-H1 (#7360) — «Підтвердити оренду»: the space's item for a request that is waiting for the host. Opened by HallRentalRequested while the request is
// Pending, closed by its confirmation, decline or cancellation, through the real handlers and the real repository, fed the payload exactly as the outbox
// stores it (the event the aggregate raised, serialised by System.Text.Json). The request store is a double: the handler asks it only for the request.
public sealed class HallRentalRequestActionItemTests : IDisposable
{
    private static readonly TenantId Studio = TenantId.New();
    private static readonly DateTimeOffset Now = new(2026, 10, 17, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset WindowStart = Now.AddDays(3);

    private readonly NotificationsDbContext _notifications = new(
        new DbContextOptionsBuilder<NotificationsDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private readonly IHallRentalRequestRepository _requests = Substitute.For<IHallRentalRequestRepository>();
    private readonly FixedTime _time = new(Now);

    public void Dispose() => _notifications.Dispose();

    private ActionItemRepository Items() => new(_notifications);

    private HallRentalRequest NewRequest(DateTimeOffset? start = null)
    {
        var request = HallRentalRequest.Request(
            Studio, new PlatformActorId(Guid.NewGuid()), Guid.NewGuid(), start ?? WindowStart, (start ?? WindowStart).AddHours(2), 24, Now);
        _requests.FindAsync(Studio, request.Id, Arg.Any<CancellationToken>()).Returns(request);
        return request;
    }

    private static TEvent Raised<TEvent>(HallRentalRequest request) => request.DomainEvents.OfType<TEvent>().Last();

    private Task SendAsync<TEvent>(ActionItemOutboxHandler<TEvent> handler, TEvent domainEvent) =>
        handler.HandleAsync(
            OutboxMessage.For(Studio, typeof(TEvent).FullName!, JsonSerializer.Serialize(domainEvent), Now),
            CancellationToken.None);

    private Task OpenAsync(HallRentalRequest request) =>
        SendAsync(new HallRentalRequestedActionItemHandler(new CreateActionItemHandler(Items()), _requests, _time), Raised<HallRentalRequested>(request));

    private ResolveActionItemsHandler Resolve() => new(Items());

    private Task<List<ActionItem>> AllAsync() => _notifications.ActionItems.AsNoTracking().ToListAsync();

    [Fact]
    public async Task APendingRequest_GivesTheSpaceAnItem_ThatExpiresWhenTheWindowStarts()
    {
        var request = NewRequest();

        await OpenAsync(request);

        var item = Assert.Single(await AllAsync());
        Assert.Equal(ActionItemType.HallRentalRequest, item.Type);
        Assert.Equal(ActionItemSubjectKind.HallRentalRequest, item.SubjectKind);
        Assert.Equal(request.Id.Value, item.SubjectId);
        Assert.Equal(ActionItemRecipient.ForSpace(Studio).ToString(), item.RecipientRef);
        Assert.Equal(Studio, item.TenantId);
        Assert.Equal(WindowStart, item.DeadlineUtc);
        Assert.True(item.IsVisibleAt(Now));
    }

    // Auto confirmation confirms the request in the same unit of work as the asking: by the time the outbox runs the handler it is not Pending, and there is
    // nothing for the host to do. The control is the test above — the same event, the request still Pending, makes an item.
    [Fact]
    public async Task ARequestThatIsNoLongerPending_GivesNoItem()
    {
        var request = NewRequest();
        request.Confirm(30000, HostLeaseId.New(), Now);

        await OpenAsync(request);

        Assert.Empty(await AllAsync());
    }

    [Fact]
    public async Task ARequestThatCannotBeFound_GivesNoItem_AndDoesNotThrow()
    {
        var request = NewRequest();
        _requests.FindAsync(Studio, request.Id, Arg.Any<CancellationToken>()).Returns((HallRentalRequest?)null);

        await OpenAsync(request);

        Assert.Empty(await AllAsync());
    }

    [Fact]
    public async Task ARedeliveredRequested_LeavesOneItem()
    {
        var request = NewRequest();

        await OpenAsync(request);
        await OpenAsync(request);

        Assert.Single(await AllAsync());
    }

    [Fact]
    public async Task TheHostConfirming_ClosesTheItemAsDone()
    {
        var request = NewRequest();
        await OpenAsync(request);
        request.Confirm(30000, HostLeaseId.New(), Now);

        await SendAsync(new HallRentalRequestConfirmedActionItemHandler(Resolve(), _time), Raised<HallRentalConfirmed>(request));

        Assert.Equal(ActionItemStatus.Done, Assert.Single(await AllAsync()).Status);
    }

    [Fact]
    public async Task TheHostDeclining_ClosesTheItemAsDone()
    {
        var request = NewRequest();
        await OpenAsync(request);
        request.Decline("hall_busy", Now);

        await SendAsync(new HallRentalRequestDeclinedActionItemHandler(Resolve(), _time), Raised<HallRentalDeclined>(request));

        // #13205 — the closed item remembers the refusal, so its row does not read «Підтверджено».
        Assert.Equal(ActionItemStatus.Declined, Assert.Single(await AllAsync()).Status);
    }

    [Fact]
    public async Task TheTeacherWithdrawingBeforeAnAnswer_ClosesTheItem()
    {
        var request = NewRequest();
        await OpenAsync(request);
        request.Cancel(RentalParty.Requester, "requester_withdrew", Now);

        await SendAsync(new HallRentalRequestCancelledActionItemHandler(Resolve(), _time), Raised<HallRentalCancelled>(request));

        Assert.False(Assert.Single(await AllAsync()).IsOpen);
    }

    [Fact]
    public async Task AnAnswerToOneRequest_LeavesAnotherRequestsItemOpen()
    {
        var answered = NewRequest();
        var waiting = NewRequest(WindowStart.AddDays(1));
        await OpenAsync(answered);
        await OpenAsync(waiting);
        answered.Decline("hall_busy", Now);

        await SendAsync(new HallRentalRequestDeclinedActionItemHandler(Resolve(), _time), Raised<HallRentalDeclined>(answered));

        var items = await AllAsync();
        Assert.Equal(2, items.Count);
        Assert.False(items.Single(i => i.SubjectId == answered.Id.Value).IsOpen);
        Assert.True(items.Single(i => i.SubjectId == waiting.Id.Value).IsOpen);
    }

    // A closed item never reopens: a redelivered Requested that arrives AFTER the answer must not bring it back, even if the store still says Pending.
    [Fact]
    public async Task ARedeliveredRequestedAfterTheAnswer_DoesNotReopenTheItem()
    {
        var request = NewRequest();
        await OpenAsync(request);
        request.Decline("hall_busy", Now);
        await SendAsync(new HallRentalRequestDeclinedActionItemHandler(Resolve(), _time), Raised<HallRentalDeclined>(request));
        _requests.FindAsync(Studio, request.Id, Arg.Any<CancellationToken>()).Returns(
            HallRentalRequest.Request(Studio, request.RequesterActorId, request.HallId, WindowStart, WindowStart.AddHours(2), 24, Now));

        await OpenAsync(request);

        Assert.False(Assert.Single(await AllAsync()).IsOpen);
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
