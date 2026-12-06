// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Notifications.ActionItems;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Component;

// D52-X69 (#12188) — «Перенести заняття · Відповісти»: the person's item for a space's proposal to move their booking, and the ends that close it. Through the real handlers and the real
// ActionItem repository, fed the payload exactly as the outbox stores it (the proposal's own events, raised by the aggregate).
public sealed class BookingTransferProposalActionItemTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2099, 5, 25, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset OriginalStart = Now.AddDays(5);
    private static readonly DateTimeOffset NewStart = Now.AddDays(7);

    private readonly NotificationsDbContext _notifications = new(
        new DbContextOptionsBuilder<NotificationsDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private readonly IScheduleSlotStartLookup _starts = Substitute.For<IScheduleSlotStartLookup>();
    private readonly FixedTime _time = new(Now);
    private readonly PlatformActorId _person = PlatformActorId.New();
    private readonly BookingAggregate _proposal;

    public BookingTransferProposalActionItemTests()
    {
        _proposal = BookingAggregate.ProposeTransfer(
            PlatformActorId.New(), _person, BookingSubject.OfActor(_person), BookingId.New(), OriginalStart, tenantOfPlace: null, SlotId.New(),
            studentIsSlotInstructor: false, slotStatusIsBookingOpen: true, NewStart, Now);
        _starts.GetStartsAsync(Arg.Any<IReadOnlyCollection<ScheduleSlotId>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<ScheduleSlotId, DateTimeOffset> { [new ScheduleSlotId(_proposal.SlotId.Value)] = NewStart });
    }

    public void Dispose() => _notifications.Dispose();

    private ActionItemRepository Items() => new(_notifications);

    private Task SendAsync<TEvent>(ActionItemOutboxHandler<TEvent> handler, TEvent domainEvent) =>
        handler.HandleAsync(OutboxMessage.For(null, typeof(TEvent).FullName!, JsonSerializer.Serialize(domainEvent), Now), CancellationToken.None);

    private Task OpenAsync() =>
        SendAsync(new BookingTransferProposedActionItemHandler(new CreateActionItemHandler(Items()), _starts, _time), _proposal.DomainEvents.OfType<BookingTransferProposed>().Single());

    private Task<List<ActionItem>> AllAsync() => _notifications.ActionItems.AsNoTracking().ToListAsync();

    [Fact]
    public async Task AProposalOpensThePersonsItem_AboutTheHeldBooking_WithTheDeadlineAndTheNewClassStart()
    {
        await OpenAsync();

        var item = Assert.Single(await AllAsync());
        Assert.Equal(ActionItemType.BookingTransferProposal, item.Type);
        Assert.Equal(ActionItemSubjectKind.Booking, item.SubjectKind);
        Assert.Equal(_proposal.Id.Value, item.SubjectId);
        Assert.Equal(OriginalStart.AddHours(-2), item.DeadlineUtc);
        Assert.Equal(NewStart, item.ClassStartsAtUtc);
        Assert.Equal(ActionItemStatus.Open, item.Status);
        Assert.Contains(_person.Value.ToString(), item.RecipientRef);
    }

    [Fact]
    public async Task ARedeliveredOpeningNeverOpensASecondItem()
    {
        await OpenAsync();
        await OpenAsync();

        Assert.Single(await AllAsync());
    }

    [Fact]
    public async Task ThePersonsAgreement_ClosesTheItemAsDone()
    {
        var original = BookingAggregate.Create(
            FlowOS.BuildingBlocks.Domain.Tenancy.TenantId.New(), ClientId.New(), SlotId.New(), false, false, true, OriginalStart, Now.AddDays(-1));
        original.Confirm(5, false, Now);
        var proposal = BookingAggregate.ProposeTransfer(
            PlatformActorId.New(), _person, BookingSubject.OfActor(_person), original.Id, OriginalStart, null, SlotId.New(), false, true, NewStart, Now);
        await SendAsync(new BookingTransferProposedActionItemHandler(new CreateActionItemHandler(Items()), _starts, _time), proposal.DomainEvents.OfType<BookingTransferProposed>().Single());
        proposal.AcceptTransferProposal(original, remainingCapacity: 3, Now.AddHours(1));

        await SendAsync(new BookingConfirmedTransferProposalActionItemHandler(new ResolveActionItemsHandler(Items()), _time), proposal.DomainEvents.OfType<BookingConfirmed>().Single());

        Assert.Equal(ActionItemStatus.Done, Assert.Single(await AllAsync()).Status);
    }

    [Fact]
    public async Task KeepingTheBooking_AndTheSpaceWithdrawing_CloseTheItemAsDone()
    {
        await OpenAsync();
        _proposal.DeclineTransferProposal(Now.AddHours(1));
        await SendAsync(new BookingTransferDeclinedActionItemHandler(new ResolveActionItemsHandler(Items()), _time), _proposal.DomainEvents.OfType<BookingTransferDeclined>().Single());
        Assert.Equal(ActionItemStatus.Done, Assert.Single(await AllAsync()).Status);

        var withdrawn = BookingAggregate.ProposeTransfer(
            PlatformActorId.New(), PlatformActorId.New(), BookingSubject.OfActor(_person), BookingId.New(), OriginalStart, null, SlotId.New(), false, true, NewStart, Now);
        _starts.GetStartsAsync(Arg.Any<IReadOnlyCollection<ScheduleSlotId>>(), Arg.Any<CancellationToken>()).Returns(new Dictionary<ScheduleSlotId, DateTimeOffset>());
        await SendAsync(new BookingTransferProposedActionItemHandler(new CreateActionItemHandler(Items()), _starts, _time), withdrawn.DomainEvents.OfType<BookingTransferProposed>().Single());
        withdrawn.WithdrawTransferProposal(Now.AddHours(1));
        await SendAsync(new BookingTransferWithdrawnActionItemHandler(new ResolveActionItemsHandler(Items()), _time), withdrawn.DomainEvents.OfType<BookingTransferWithdrawn>().Single());

        Assert.All(await AllAsync(), i => Assert.Equal(ActionItemStatus.Done, i.Status));
    }

    [Fact]
    public async Task ALapsedDeadlineClosesTheItemAsExpired_NotAsDone()
    {
        await OpenAsync();
        _proposal.ExpireTransferProposal(OriginalStart.AddHours(-2));

        await SendAsync(new BookingTransferExpiredActionItemHandler(new ResolveActionItemsHandler(Items()), _time), _proposal.DomainEvents.OfType<BookingTransferExpired>().Single());

        Assert.Equal(ActionItemStatus.Expired, Assert.Single(await AllAsync()).Status);
    }

    [Fact]
    public async Task AnOrdinaryBookingsConfirmationClosesNothing()
    {
        await OpenAsync();
        var ordinary = BookingAggregate.CreateForVenuelessEvent(PlatformActorId.New(), SlotId.New(), false, true, NewStart, Now);
        ordinary.Confirm(5, false, Now);

        await SendAsync(new BookingConfirmedTransferProposalActionItemHandler(new ResolveActionItemsHandler(Items()), _time), ordinary.DomainEvents.OfType<BookingConfirmed>().Single());

        Assert.Equal(ActionItemStatus.Open, Assert.Single(await AllAsync()).Status);
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
