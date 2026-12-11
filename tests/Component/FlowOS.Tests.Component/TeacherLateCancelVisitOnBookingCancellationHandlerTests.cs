// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Memberships;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Configuration;
using NSubstitute;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;

namespace FlowOS.Tests.Component;

// #12666 (owner, 2026-12-11) — the outbox side of the late-cancel visit for a teacher's own abonement: only a cancellation that kept the payment (WithoutRefund),
// only a booking that recorded a teacher abonement, drawn once, never failing the row when the abonement cannot give a visit.
public sealed class TeacherLateCancelVisitOnBookingCancellationHandlerTests
{
    private static readonly DateTimeOffset Booked = new(2098, 12, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset CancelledAt = new(2099, 1, 3, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset ClassStart = new(2099, 1, 4, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly FirstDay = new(2099, 1, 1);

    private readonly PlatformActorId _teacher = PlatformActorId.New();
    private readonly PlatformActorId _student = PlatformActorId.New();
    private readonly IBookingRepository _bookings = Substitute.For<IBookingRepository>();
    private readonly IScheduleSlotRepository _slots = Substitute.For<IScheduleSlotRepository>();
    private readonly ITeacherMembershipRepository _memberships = Substitute.For<ITeacherMembershipRepository>();

    private TeacherLateCancelVisitOnBookingCancellationHandler Handler(bool flagOn = true) =>
        new(_bookings, _slots, new ConsumeTeacherLateCancelVisitHandler(_memberships, new FixedClock()),
            new StudioTime(new ConfigurationBuilder().Build()),
            flagOn ? new OnlyReleaseFlagGate(ReleaseFlags.MembershipsTeacherSales) : new OffReleaseFlagGate());

    private TeacherMembership Abonement(int visits = 4, bool unlimited = false, int days = 30)
    {
        var m = TeacherMembershipPlan.Create(_teacher, "Пакет", visits, unlimited, days, 80000, Booked).Sell(_student, FirstDay, Booked);
        _memberships.FindAsync(m.Id, _teacher, Arg.Any<CancellationToken>()).Returns(m);
        return m;
    }

    private BookingAggregate BookingOn(TeacherMembership? abonement, TenantId? hall = null)
    {
        var slot = ScheduleSlot.Create(
            hall, "Hatha", new TimeRange(ClassStart, ClassStart.AddHours(1)), 10, "Hatha",
            hallId: hall is null ? null : HallId.New(), location: hall is null ? "Park" : null, ownedBy: SlotOwner.Practitioner(_teacher));
        _slots.FindByIdAsync(slot.Id, Arg.Any<CancellationToken>()).Returns(slot);

        var slotId = new BookingSlotId(slot.Id.Value);
        var booking = hall is null
            ? BookingAggregate.CreateForVenuelessEvent(_student, slotId, false, true, ClassStart, Booked, teacherMembershipId: abonement?.Id.Value)
            : BookingAggregate.CreateForActorOnTenantSlot(_student, hall!.Value, slotId, true, false, true, ClassStart, Booked, teacherMembershipId: abonement?.Id.Value);
        booking.Confirm(5, duplicateActiveBooking: false, Booked);
        _bookings.GetByIdsAsync(Arg.Any<IReadOnlyCollection<FlowOS.Modules.Booking.Domain.ValueObjects.BookingId>>(), Arg.Any<CancellationToken>())
            .Returns(ci => (IReadOnlyList<BookingAggregate>)[booking]);
        return booking;
    }

    private static OutboxMessage Cancelled(BookingAggregate b, bool withoutRefund) => OutboxMessage.For(
        TenantId.New(),
        "FlowOS.Modules.Booking.Domain.Events.BookingCancelled",
        JsonSerializer.Serialize(new { BookingId = new { Value = b.Id.Value }, OccurredAtUtc = CancelledAt, WithoutRefund = withoutRefund }),
        CancelledAt);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ALateCancelOfABookingOnTheTeachersAbonement_TakesOneVisit_WithAndWithoutAHall(bool inAHall)
    {
        var m = Abonement();
        var booking = BookingOn(m, inAHall ? TenantId.New() : null);

        await Handler().HandleAsync(Cancelled(booking, withoutRefund: true), CancellationToken.None);

        Assert.Equal(3, m.RemainingVisits);
    }

    [Fact]
    public async Task ARepeatedDelivery_TakesNothingMore()
    {
        var m = Abonement();
        var booking = BookingOn(m);

        await Handler().HandleAsync(Cancelled(booking, withoutRefund: true), CancellationToken.None);
        await Handler().HandleAsync(Cancelled(booking, withoutRefund: true), CancellationToken.None);

        Assert.Equal(3, m.RemainingVisits);
    }

    [Fact]
    public async Task ACancelInsideTheWindow_TakesNothing()
    {
        var m = Abonement();
        var booking = BookingOn(m);

        await Handler().HandleAsync(Cancelled(booking, withoutRefund: false), CancellationToken.None);

        Assert.Equal(4, m.RemainingVisits);
    }

    [Fact]
    public async Task ALateCancelOfABookingThatPaidInMoney_ReadsNoAbonement()
    {
        var booking = BookingOn(abonement: null);

        await Handler().HandleAsync(Cancelled(booking, withoutRefund: true), CancellationToken.None);

        await _memberships.DidNotReceiveWithAnyArgs().FindAsync(default, default, default);
    }

    [Fact]
    public async Task WithTheFlagOff_NothingIsRead()
    {
        var m = Abonement();
        var booking = BookingOn(m);

        await Handler(flagOn: false).HandleAsync(Cancelled(booking, withoutRefund: true), CancellationToken.None);

        Assert.Equal(4, m.RemainingVisits);
        await _bookings.DidNotReceiveWithAnyArgs().GetByIdsAsync(default!, default);
    }

    // The row must stay deliverable: a spent, ended or unlimited abonement simply gives no visit.
    [Theory]
    [InlineData(0, false, 30)]
    [InlineData(4, true, 30)]
    public async Task AnAbonementThatCannotGiveAVisit_TakesNothing_AndDoesNotFailTheRow(int visits, bool unlimited, int days)
    {
        var m = Abonement(visits: Math.Max(visits, 1), unlimited, days);
        var booking = BookingOn(m);
        if (visits == 0)
        {
            m.TryRedeemVisit(Guid.NewGuid(), _teacher, FirstDay, Booked);
            while (m.RemainingVisits > 0)
                m.TryRedeemVisit(Guid.NewGuid(), _teacher, FirstDay, Booked);
        }

        var before = m.RemainingVisits;

        await Handler().HandleAsync(Cancelled(booking, withoutRefund: true), CancellationToken.None);

        Assert.Equal(before, m.RemainingVisits);
        await _memberships.DidNotReceiveWithAnyArgs().SaveChangesAsync(default);
    }

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => CancelledAt;
    }
}
