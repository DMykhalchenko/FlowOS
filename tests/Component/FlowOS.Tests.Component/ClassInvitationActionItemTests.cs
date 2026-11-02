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

// DEC-394 (#9279) — «Марія Б. · Відповісти»: the student's item for a teacher's invitation, and the four ends that close it. Through the real handlers and the real ActionItem repository,
// fed the payload exactly as the outbox stores it (the invitation's own events, raised by the aggregate).
public sealed class ClassInvitationActionItemTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2099, 5, 25, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Start = Now.AddDays(5);
    private static readonly DateTimeOffset Deadline = Now.AddDays(4);

    private readonly NotificationsDbContext _notifications = new(
        new DbContextOptionsBuilder<NotificationsDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private readonly IScheduleSlotStartLookup _starts = Substitute.For<IScheduleSlotStartLookup>();
    private readonly FixedTime _time = new(Now);
    private readonly PlatformActorId _student = PlatformActorId.New();
    private readonly BookingAggregate _invitation;

    public ClassInvitationActionItemTests()
    {
        _invitation = BookingAggregate.InviteStudent(
            PlatformActorId.New(), _student, tenantOfPlace: null, SlotId.New(), slotOwnerIsTeacher: true, studentIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, Start, Now, Deadline);
        _starts.GetStartsAsync(Arg.Any<IReadOnlyCollection<ScheduleSlotId>>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<ScheduleSlotId, DateTimeOffset> { [new ScheduleSlotId(_invitation.SlotId.Value)] = Start });
    }

    public void Dispose() => _notifications.Dispose();

    private ActionItemRepository Items() => new(_notifications);

    private Task SendAsync<TEvent>(ActionItemOutboxHandler<TEvent> handler, TEvent domainEvent) =>
        handler.HandleAsync(OutboxMessage.For(null, typeof(TEvent).FullName!, JsonSerializer.Serialize(domainEvent), Now), CancellationToken.None);

    private Task OpenAsync() =>
        SendAsync(new BookingInvitedActionItemHandler(new CreateActionItemHandler(Items()), _starts, _time), _invitation.DomainEvents.OfType<BookingInvited>().Single());

    private Task<List<ActionItem>> AllAsync() => _notifications.ActionItems.AsNoTracking().ToListAsync();

    [Fact]
    public async Task AnInvitationOpensTheStudentsItem_AboutTheBooking_WithTheDeadlineAndTheClassStart()
    {
        await OpenAsync();

        var item = Assert.Single(await AllAsync());
        Assert.Equal(ActionItemType.ClassInvitation, item.Type);
        Assert.Equal(ActionItemSubjectKind.Booking, item.SubjectKind);
        Assert.Equal(_invitation.Id.Value, item.SubjectId);
        Assert.Equal(Deadline, item.DeadlineUtc);
        Assert.Equal(Start, item.ClassStartsAtUtc);
        Assert.Equal(ActionItemStatus.Open, item.Status);
        Assert.Contains(_student.Value.ToString(), item.RecipientRef);
        Assert.Null(item.TenantId);
    }

    [Fact]
    public async Task ARedeliveredOpeningNeverOpensASecondItem()
    {
        await OpenAsync();
        await OpenAsync();

        Assert.Single(await AllAsync());
    }

    [Fact]
    public async Task TheStudentsAcceptanceClosesTheItemAsDone()
    {
        await OpenAsync();
        var invitation = _invitation;
        invitation.AcceptInvitation(remainingCapacity: 3, Now.AddHours(1));

        await SendAsync(new BookingConfirmedClassInvitationActionItemHandler(new ResolveActionItemsHandler(Items()), _time), invitation.DomainEvents.OfType<BookingConfirmed>().Single());

        Assert.Equal(ActionItemStatus.Done, Assert.Single(await AllAsync()).Status);
    }

    [Fact]
    public async Task ADeclineAndAWithdrawalCloseTheItemAsDone()
    {
        await OpenAsync();
        _invitation.DeclineInvitation(Now.AddHours(1));
        await SendAsync(new BookingInvitationDeclinedActionItemHandler(new ResolveActionItemsHandler(Items()), _time), _invitation.DomainEvents.OfType<BookingInvitationDeclined>().Single());
        Assert.Equal(ActionItemStatus.Done, Assert.Single(await AllAsync()).Status);

        var withdrawn = BookingAggregate.InviteStudent(
            PlatformActorId.New(), PlatformActorId.New(), null, SlotId.New(), true, false, true, Start, Now, Deadline);
        _starts.GetStartsAsync(Arg.Any<IReadOnlyCollection<ScheduleSlotId>>(), Arg.Any<CancellationToken>()).Returns(new Dictionary<ScheduleSlotId, DateTimeOffset>());
        await SendAsync(new BookingInvitedActionItemHandler(new CreateActionItemHandler(Items()), _starts, _time), withdrawn.DomainEvents.OfType<BookingInvited>().Single());
        withdrawn.WithdrawInvitation(Now.AddHours(1));
        await SendAsync(new BookingInvitationWithdrawnActionItemHandler(new ResolveActionItemsHandler(Items()), _time), withdrawn.DomainEvents.OfType<BookingInvitationWithdrawn>().Single());

        Assert.All(await AllAsync(), i => Assert.Equal(ActionItemStatus.Done, i.Status));
    }

    [Fact]
    public async Task ALapsedDeadlineClosesTheItemAsExpired_NotAsDone()
    {
        await OpenAsync();
        _invitation.ExpireInvitation(Deadline);

        await SendAsync(new BookingInvitationExpiredActionItemHandler(new ResolveActionItemsHandler(Items()), _time), _invitation.DomainEvents.OfType<BookingInvitationExpired>().Single());

        Assert.Equal(ActionItemStatus.Expired, Assert.Single(await AllAsync()).Status);
    }

    [Fact]
    public async Task AnOrdinaryBookingsConfirmationClosesNothing()
    {
        await OpenAsync();
        var ordinary = BookingAggregate.CreateForVenuelessEvent(PlatformActorId.New(), SlotId.New(), false, true, Start, Now);
        ordinary.Confirm(5, false, Now);

        await SendAsync(new BookingConfirmedClassInvitationActionItemHandler(new ResolveActionItemsHandler(Items()), _time), ordinary.DomainEvents.OfType<BookingConfirmed>().Single());

        Assert.Equal(ActionItemStatus.Open, Assert.Single(await AllAsync()).Status);
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
