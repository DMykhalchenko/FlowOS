// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.Events;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Unit.Booking.Domain;

// #12666 — a student's booking of a teacher's own class records the teacher's abonement it was made against, apart from MembershipId (the studio's), and
// BookingConfirmed carries it so the order can owe nothing and the seal can draw from it.
public sealed class BookingTeacherMembershipTests
{
    private static readonly DateTimeOffset Now = new(2030, 6, 1, 8, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset ClassStart = Now.AddHours(10);

    [Fact]
    public void AVenuelessBooking_RecordsTheTeachersAbonement_AndConfirmationCarriesIt_NotAsAStudioMembership()
    {
        var abonement = Guid.NewGuid();
        var booking = BookingAggregate.CreateForVenuelessEvent(
            PlatformActorId.New(), SlotId.New(), bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true, ClassStart, Now, teacherMembershipId: abonement);

        booking.Confirm(remainingCapacity: 5, duplicateActiveBooking: false, Now);

        Assert.Equal(abonement, booking.TeacherMembershipId);
        Assert.Null(booking.MembershipId);
        var confirmed = Assert.Single(booking.DomainEvents.OfType<BookingConfirmed>());
        Assert.Equal(abonement, confirmed.TeacherMembershipId);
        Assert.Null(confirmed.MembershipId);
    }

    [Fact]
    public void ABookingOfAHallClass_RecordsIt_TooAndOneWithNoAbonementRecordsNone()
    {
        var abonement = Guid.NewGuid();
        var withIt = BookingAggregate.CreateForActorOnTenantSlot(
            PlatformActorId.New(), TenantId.New(), SlotId.New(), slotOwnerIsPractitioner: true, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, ClassStart, Now, teacherMembershipId: abonement);
        var without = BookingAggregate.CreateForActorOnTenantSlot(
            PlatformActorId.New(), TenantId.New(), SlotId.New(), slotOwnerIsPractitioner: true, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, ClassStart, Now);

        Assert.Equal(abonement, withIt.TeacherMembershipId);
        Assert.Null(without.TeacherMembershipId);
    }
}
