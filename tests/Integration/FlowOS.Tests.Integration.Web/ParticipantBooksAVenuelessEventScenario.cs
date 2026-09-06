// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Booking.Infrastructure.Persistence;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Infrastructure.Persistence;
using FlowOS.Tests.TestKit;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// #5159 — the missing caller #5158 left for #5126's parent: a participant's own authenticated action,
// resolving their own PlatformActorId, confirms a booking against a venue-less (TenantId-null)
// ScheduleSlot. Runs the real handler chain (CreateVenuelessBookingHandler + BookingRepository) against a
// real database, exactly as HostBooksTheClassTheyTeachScenario does for the tenant-scoped path — the
// aggregate's own rules (Booking.CreateForVenuelessEvent) already have unit coverage
// (BookingTests.CreateForVenuelessEvent_*); this is the CALLER's own wiring, including the DB-level
// duplicate-booking backstop (ux_bookings_active_actor_slot) that only a real database can prove.
[Trait("Category", "RequiresContainer")]
[Collection(ScenarioCollection.Name)]
public sealed class ParticipantBooksAVenuelessEventScenario
{
    private readonly ScenarioWorld _world;

    public ParticipantBooksAVenuelessEventScenario(ScenarioWorld world) => _world = world;

    [Fact]
    public async Task AParticipant_ConfirmsABookingAgainstAVenuelessSlot_WithNoTenantAtAll()
    {
        var hostActor = new PlatformActorId(Guid.NewGuid());
        var participantActor = new PlatformActorId(Guid.NewGuid());
        var slotId = await AVenuelessEventHostedByAsync(hostActor);

        var dto = await BookAsAsync(participantActor, slotId, capacity: 5);

        Assert.Equal("Confirmed", dto.Status);
        Assert.Equal(participantActor.Value, dto.ParticipantActorId);

        // The fact that matters more than the DTO: what actually persisted has NO tenant at all, and its
        // subject is the participant's own PlatformActorId — not folded into a tenant-scoped CRM Client,
        // which this feature has no equivalent of (#5126 records ClientBase participation only).
        await using var bookingDb = new BookingDbContext(_world.OptionsFor<BookingDbContext>());
        var stored = await bookingDb.Bookings.SingleAsync(b => b.Id == new BookingId(dto.Id));
        Assert.Null(stored.TenantIdOrNull);
        Assert.Equal(BookingSubjectKind.PlatformActor, stored.SubjectKind);
        Assert.Equal(participantActor.Value, stored.SubjectId);
        Assert.Equal(BookingStatus.Confirmed, stored.Status);
    }

    // The DB-level backstop DEC-119 added specifically for this axis (ux_bookings_active_actor_slot) —
    // proof only a real database can give, unlike the fake-repo handler tests.
    [Fact]
    public async Task ASecondBookingAttempt_ByTheSameParticipant_OnTheSameSlot_IsRefused()
    {
        var hostActor = new PlatformActorId(Guid.NewGuid());
        var participantActor = new PlatformActorId(Guid.NewGuid());
        var slotId = await AVenuelessEventHostedByAsync(hostActor);

        await BookAsAsync(participantActor, slotId, capacity: 5);

        var secondAttempt = () => BookAsAsync(participantActor, slotId, capacity: 5);

        var refusal = await Assert.ThrowsAsync<InvalidOperationException>(secondAttempt);
        Assert.Equal("booking.duplicate_active_booking", refusal.Message);
    }

    // ── the world: a venue-less (hoteling) event with no studio at all ────────────────────────────────

    private async Task<Guid> AVenuelessEventHostedByAsync(PlatformActorId hostActor)
    {
        await using var db = new SchedulingDbContext(_world.OptionsFor<SchedulingDbContext>());

        var start = _world.Clock.Tomorrow(10);
        var slot = ScheduleSlot.Create(
            tenantId: null, "Йога у парку", new TimeRange(start, start.AddHours(1)),
            capacity: 5, discipline: "hatha-yoga", hallId: null,
            ownedBy: FlowOS.Modules.Scheduling.Domain.ValueObjects.SlotOwner.Practitioner(hostActor));
        slot.OpenBooking();

        var slots = new ScheduleSlotRepository(db);
        await slots.AddAsync(slot, CancellationToken.None);
        await slots.SaveChangesAsync(CancellationToken.None);

        return slot.Id.Value;
    }

    // The chain exactly as VenuelessBookingEndpoints runs it: no tenant, no CRM client — the participant's
    // own PlatformActorId goes straight to the booking handler.
    private async Task<FlowOS.Modules.Booking.Application.Queries.VenuelessBookingDto> BookAsAsync(
        PlatformActorId participantActor, Guid slotId, int capacity)
    {
        await using var bookingDb = new BookingDbContext(_world.OptionsFor<BookingDbContext>());
        return await new CreateVenuelessBookingHandler(new BookingRepository(bookingDb)).HandleAsync(
            new CreateVenuelessBookingCommand(
                participantActor, new SlotId(slotId), SlotCapacity: capacity,
                BookerIsSlotInstructor: false,
                SlotStartUtc: _world.Clock.Tomorrow(10),
                SlotStatusIsBookingOpen: true),
            CancellationToken.None);
    }
}
