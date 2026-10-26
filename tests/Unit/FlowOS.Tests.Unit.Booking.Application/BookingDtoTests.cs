using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Unit.Booking.Application;

// #7480 / DEC-276 — BookingDto.From used to read b.ClientId.Value, which THROWS for a PlatformActor
// subject (design note §7.1). Once a practitioner's leased-hall booking (actor subject + tenant of the
// place) can flow through the ~15 readers that build this DTO, every one of them would have failed at
// From() before its own line. These tests pin the two halves of the fix: From() is now total over both
// subject kinds, and the backward-compatible ClientId property throws only for the actor subject.
public sealed class BookingDtoTests
{
    private static readonly DateTimeOffset FixedNow = new(2026, 10, 19, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset FixedSlotStart = FixedNow.AddHours(1);

    [Fact]
    public void From_AClientSubjectBooking_ExposesClientId()
    {
        var clientId = ClientId.New();
        var booking = BookingAggregate.Create(
            TenantId.New(), clientId, SlotId.New(), tenantSuspended: false, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: FixedSlotStart, nowUtc: FixedNow);

        var dto = BookingDto.From(booking);

        Assert.Equal(BookingSubjectKind.Client, dto.SubjectKind);
        Assert.Equal(clientId.Value, dto.SubjectId);
        Assert.Equal(clientId.Value, dto.ClientId);
    }

    [Fact]
    public void From_AnActorSubjectBookingOnATenantSlot_DoesNotThrow_AndCarriesTheActorSubject()
    {
        var actorId = PlatformActorId.New();
        var booking = BookingAggregate.CreateForActorOnTenantSlot(
            actorId, TenantId.New(), SlotId.New(), slotOwnerIsPractitioner: true, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: FixedSlotStart, nowUtc: FixedNow);

        var dto = BookingDto.From(booking);

        Assert.Equal(BookingSubjectKind.PlatformActor, dto.SubjectKind);
        Assert.Equal(actorId.Value, dto.SubjectId);
        Assert.Equal(actorId, dto.Subject.AsPlatformActorId());
    }

    [Fact]
    public void ClientId_OnAnActorSubjectDto_Throws()
    {
        var booking = BookingAggregate.CreateForVenuelessEvent(
            PlatformActorId.New(), SlotId.New(), bookerIsSlotInstructor: false, slotStatusIsBookingOpen: true,
            slotStartUtc: FixedSlotStart, nowUtc: FixedNow);

        var dto = BookingDto.From(booking);

        var ex = Assert.Throws<InvalidOperationException>(() => dto.ClientId);
        Assert.Equal("booking.client_id_not_applicable_for_platform_subject", ex.Message);
    }

    [Fact]
    public void ToString_OnAnActorSubjectDto_DoesNotThrow()
    {
        var actorId = PlatformActorId.New();
        var booking = BookingAggregate.CreateForActorOnTenantSlot(
            actorId, TenantId.New(), SlotId.New(), slotOwnerIsPractitioner: true, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: FixedSlotStart, nowUtc: FixedNow);

        var text = BookingDto.From(booking).ToString();

        Assert.Contains(actorId.Value.ToString(), text);
    }
}
