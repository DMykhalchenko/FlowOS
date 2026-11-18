// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Web.Memberships;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Configuration;
using NSubstitute;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;

namespace FlowOS.Tests.Component;

// DEC-420 / #10849 — the outbox side of the late-cancel visit: only a cancellation that kept the payment (WithoutRefund), only
// a booking that was paid from a membership, and the day is the studio's.
public sealed class LateCancelVisitOnBookingCancellationHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 18, 10, 0, 0, TimeSpan.Zero);
    private readonly TenantId _tenant = TenantId.New();
    private readonly IBookingRepository _bookings = Substitute.For<IBookingRepository>();
    private readonly IMembershipRepository _memberships = Substitute.For<IMembershipRepository>();

    private LateCancelVisitOnBookingCancellationHandler Handler() =>
        new(_bookings, new ConsumeLateCancelVisitHandler(_memberships, new FixedClock(Now)), new StudioTime(new ConfigurationBuilder().Build()));

    private BookingAggregate BookingOn(Guid? membershipId)
    {
        var b = BookingAggregate.Create(
            _tenant, new BookingClientId(Guid.NewGuid()), new SlotId(Guid.NewGuid()), tenantSuspended: false, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: Now.AddDays(1), nowUtc: Now, membershipId: membershipId);
        b.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, Now);
        _bookings.FindAsync(b.Id, _tenant, Arg.Any<CancellationToken>()).Returns(b);
        return b;
    }

    private OutboxMessage Cancelled(BookingAggregate b, bool withoutRefund) => OutboxMessage.For(
        _tenant,
        "FlowOS.Modules.Booking.Domain.Events.BookingCancelled",
        JsonSerializer.Serialize(new
        {
            TenantId = new { Value = _tenant.Value },
            BookingId = new { Value = b.Id.Value },
            OccurredAtUtc = Now,
            WithoutRefund = withoutRefund,
        }),
        Now);

    [Fact]
    public async Task ALateCancelOfABookingPaidFromAMembership_TakesOneVisit()
    {
        var m = Membership.Create(_tenant, MembershipClientId.New(), "Базовий", 4, Now.AddDays(-1), Now.AddDays(30));
        _memberships.FindAsync(m.Id, _tenant, Arg.Any<CancellationToken>()).Returns(m);
        var booking = BookingOn(m.Id.Value);

        await Handler().HandleAsync(Cancelled(booking, withoutRefund: true), CancellationToken.None);

        Assert.Equal(3, m.RemainingVisits);
    }

    [Fact]
    public async Task APlainCancelInsideTheWindow_TakesNothing()
    {
        var m = Membership.Create(_tenant, MembershipClientId.New(), "Базовий", 4, Now.AddDays(-1), Now.AddDays(30));
        _memberships.FindAsync(m.Id, _tenant, Arg.Any<CancellationToken>()).Returns(m);
        var booking = BookingOn(m.Id.Value);

        await Handler().HandleAsync(Cancelled(booking, withoutRefund: false), CancellationToken.None);

        Assert.Equal(4, m.RemainingVisits);
    }

    [Fact]
    public async Task ALateCancelOfABookingPaidInMoney_TakesNothing()
    {
        var booking = BookingOn(membershipId: null);

        await Handler().HandleAsync(Cancelled(booking, withoutRefund: true), CancellationToken.None);

        await _memberships.DidNotReceiveWithAnyArgs().FindAsync(default, default, default);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
