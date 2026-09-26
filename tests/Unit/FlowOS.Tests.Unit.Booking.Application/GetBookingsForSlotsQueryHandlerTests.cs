using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using Xunit;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Tests.Unit.Booking.Application;

// #6294 — a teacher's slot set holds studio bookings AND venue-less ones, so the read must project both
// subject kinds without touching the throwing ClientId/TenantId views, and return only the given slots.
public sealed class GetBookingsForSlotsQueryHandlerTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    [Fact]
    public async Task Handle_ProjectsBothSubjectKinds_AndOnlyTheGivenSlots()
    {
        var tenant = TenantId.New();
        var client = ClientId.New();
        var participant = new PlatformActorId(Guid.NewGuid());
        var studioSlot = SlotId.New();
        var venuelessSlot = SlotId.New();
        var someoneElsesSlot = SlotId.New();

        var repo = new FakeBookingRepository();
        await repo.AddAsync(BookingAggregate.Create(tenant, client, studioSlot, tenantSuspended: false, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: Now.AddDays(1), nowUtc: Now), CancellationToken.None);
        await repo.AddAsync(BookingAggregate.CreateForVenuelessEvent(participant, venuelessSlot, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: Now.AddDays(1), nowUtc: Now), CancellationToken.None);
        await repo.AddAsync(BookingAggregate.Create(tenant, ClientId.New(), someoneElsesSlot, tenantSuspended: false, bookerIsSlotInstructor: false,
            slotStatusIsBookingOpen: true, slotStartUtc: Now.AddDays(1), nowUtc: Now), CancellationToken.None);

        var result = await new GetBookingsForSlotsQueryHandler(repo).HandleAsync(
            new GetBookingsForSlotsQuery([studioSlot.Value, venuelessSlot.Value]), CancellationToken.None);

        Assert.Equal(2, result.Count);
        var studio = Assert.Single(result, b => b.SlotId == studioSlot.Value);
        Assert.Equal(BookingSubjectKind.Client, studio.SubjectKind);
        Assert.Equal(client.Value, studio.SubjectId);
        Assert.Equal(tenant.Value, studio.TenantId);
        var venueless = Assert.Single(result, b => b.SlotId == venuelessSlot.Value);
        Assert.Equal(BookingSubjectKind.PlatformActor, venueless.SubjectKind);
        Assert.Equal(participant.Value, venueless.SubjectId);
        Assert.Null(venueless.TenantId);
    }
}
