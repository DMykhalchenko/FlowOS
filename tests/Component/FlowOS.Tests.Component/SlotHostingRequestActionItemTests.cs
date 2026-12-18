// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.Events;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Notifications.ActionItems;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// DEC-249 D21-K1 (#7422) — «Підтвердити заняття»: the studio's item for a hosting request waiting on it. Opened by
// SlotHostingRequestSent while Pending, closed by its confirmation/decline/cancellation — through the real handlers
// and the real ActionItem repository, fed the payload exactly as the outbox stores it. The request store is a
// double: the Sent handler asks it only to re-read the request's status.
public sealed class SlotHostingRequestActionItemTests : IDisposable
{
    private static readonly TenantId Studio = TenantId.New();
    private static readonly DateTimeOffset Now = new(2026, 10, 20, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Start = Now.AddDays(3);

    private readonly NotificationsDbContext _notifications = new(
        new DbContextOptionsBuilder<NotificationsDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private readonly ISlotHostingRequestRepository _requests = Substitute.For<ISlotHostingRequestRepository>();
    private readonly FixedTime _time = new(Now);

    public void Dispose() => _notifications.Dispose();

    private ActionItemRepository Items() => new(_notifications);

    private SlotHostingRequest NewRequest(DateTimeOffset? start = null)
    {
        var request = SlotHostingRequest.Request(
            Studio, new PlatformActorId(Guid.NewGuid()), "Visiting Flow", new TimeRange(start ?? Start, (start ?? Start).AddHours(1)),
            10, "Hatha", null, null, null, ScheduleEventType.Class, ClassFormat.InPerson, null, false, null, Now);
        _requests.FindAsync(Studio, request.Id, Arg.Any<CancellationToken>()).Returns(request);
        return request;
    }

    private static TEvent Raised<TEvent>(SlotHostingRequest request) => request.DomainEvents.OfType<TEvent>().Last();

    private Task SendAsync<TEvent>(ActionItemOutboxHandler<TEvent> handler, TEvent domainEvent) =>
        handler.HandleAsync(
            OutboxMessage.For(Studio, typeof(TEvent).FullName!, JsonSerializer.Serialize(domainEvent), Now),
            CancellationToken.None);

    private Task OpenAsync(SlotHostingRequest request) =>
        SendAsync(new SlotHostingRequestSentActionItemHandler(new CreateActionItemHandler(Items()), _requests, _time), Raised<SlotHostingRequestSent>(request));

    private ResolveActionItemsHandler Resolve() => new(Items());

    private Task<List<ActionItem>> AllAsync() => _notifications.ActionItems.AsNoTracking().ToListAsync();

    [Fact]
    public async Task APendingRequest_GivesTheStudioAnItem_ThatExpiresWhenTheClassStarts()
    {
        var request = NewRequest();

        await OpenAsync(request);

        var item = Assert.Single(await AllAsync());
        Assert.Equal(ActionItemType.SlotHostingRequest, item.Type);
        Assert.Equal(ActionItemSubjectKind.SlotHostingRequest, item.SubjectKind);
        Assert.Equal(request.Id.Value, item.SubjectId);
        Assert.Equal(ActionItemRecipient.ForSpace(Studio).ToString(), item.RecipientRef);
        Assert.Equal(Studio, item.TenantId);
        Assert.Equal(Start, item.DeadlineUtc);
        Assert.True(item.IsVisibleAt(Now));
    }

    [Fact]
    public async Task ARequestNoLongerPending_GivesNoItem()
    {
        var request = NewRequest();
        request.Confirm(ScheduleSlotId.New(), Now);

        await OpenAsync(request);

        Assert.Empty(await AllAsync());
    }

    [Fact]
    public async Task ARequestThatCannotBeFound_GivesNoItem_AndDoesNotThrow()
    {
        var request = NewRequest();
        _requests.FindAsync(Studio, request.Id, Arg.Any<CancellationToken>()).Returns((SlotHostingRequest?)null);

        await OpenAsync(request);

        Assert.Empty(await AllAsync());
    }

    [Fact]
    public async Task ARedeliveredSent_LeavesOneItem()
    {
        var request = NewRequest();

        await OpenAsync(request);
        await OpenAsync(request);

        Assert.Single(await AllAsync());
    }

    [Fact]
    public async Task TheStudioConfirming_ClosesTheItemAsDone()
    {
        var request = NewRequest();
        await OpenAsync(request);
        request.Confirm(ScheduleSlotId.New(), Now);

        await SendAsync(new SlotHostingRequestConfirmedActionItemHandler(Resolve(), _time), Raised<SlotHostingRequestConfirmed>(request));

        Assert.Equal(ActionItemStatus.Done, Assert.Single(await AllAsync()).Status);
    }

    [Fact]
    public async Task TheStudioDeclining_ClosesTheItemAsDone()
    {
        var request = NewRequest();
        await OpenAsync(request);
        request.Decline("full", Now);

        await SendAsync(new SlotHostingRequestDeclinedActionItemHandler(Resolve(), _time), Raised<SlotHostingRequestDeclined>(request));

        // #13209 — the closed item remembers the refusal, so its row does not read «Підтверджено».
        Assert.Equal(ActionItemStatus.Declined, Assert.Single(await AllAsync()).Status);
    }

    [Fact]
    public async Task TheTeacherWithdrawing_ClosesTheItem()
    {
        var request = NewRequest();
        await OpenAsync(request);
        request.Cancel(HostingParty.Teacher, "withdrew", Now);

        await SendAsync(new SlotHostingRequestCancelledActionItemHandler(Resolve(), _time), Raised<SlotHostingRequestCancelled>(request));

        Assert.False(Assert.Single(await AllAsync()).IsOpen);
    }

    [Fact]
    public async Task AnAnswerToOneRequest_LeavesAnotherRequestsItemOpen()
    {
        var answered = NewRequest();
        var waiting = NewRequest(Start.AddDays(1));
        await OpenAsync(answered);
        await OpenAsync(waiting);
        answered.Decline("full", Now);

        await SendAsync(new SlotHostingRequestDeclinedActionItemHandler(Resolve(), _time), Raised<SlotHostingRequestDeclined>(answered));

        var items = await AllAsync();
        Assert.Equal(2, items.Count);
        Assert.False(items.Single(i => i.SubjectId == answered.Id.Value).IsOpen);
        Assert.True(items.Single(i => i.SubjectId == waiting.Id.Value).IsOpen);
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
