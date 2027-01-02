// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Attribution;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Booking;

public sealed class VenuelessBookingClient : IVenuelessBookingClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public VenuelessBookingClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<VenuelessBookingDto> BookAsync(Guid slotId, PlatformActorId actorId, BookingAuthor author, AttributionInfo? attribution, CancellationToken cancellationToken, ConsentRecord? consent = null, AttributionInfo? lastTouch = null, string? studentNote = null, AttendanceMode? attendanceMode = null)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var scheduleSlotId = new ScheduleSlotId(slotId);
        var slot = await sp.GetRequiredService<IScheduleSlotRepository>()
            .FindByIdAsync(scheduleSlotId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("schedule.slot_not_found");

        // Same law VenuelessBookingEndpoints.cs states: a tenant-scoped slot carries tenant concepts
        // (suspension, the booking-acceptance gate, trial eligibility, memberships, confirmation gates)
        // this door knows nothing about — routing one through here would silently skip every one of them.
        // #7480 — asked through the selector: the route follows the slot's OWNER. A practitioner's class in a studio's hall (Actor route with
        // the hall's tenant) is booked by the same door once Release.Booking.RouteByOwner is on; until then it is refused as before.
        var booker = sp.GetRequiredService<ActorSlotBooker>();
        if (!booker.CanBook(slot))
            throw new InvalidOperationException("booking.not_a_venueless_slot");

        if (!slot.IsBookableAt(DateTimeOffset.UtcNow))
            throw new InvalidOperationException("schedule.slot_not_bookable");

        // #3006 — asked before the attempt: the teacher of this class is refused a seat in it.
        var bookerIsSlotInstructor = await sp.GetRequiredService<IsActorSlotInstructorHandler>()
            .HandleAsync(new IsActorSlotInstructorQuery(slot.Id, actorId), cancellationToken).ConfigureAwait(false);

        var booking = await booker.BookAsync(
            slot, actorId, author, bookerIsSlotInstructor, attendanceMode ?? AttendanceModeDefaults.For(slot.Format), attribution, cancellationToken, consent, lastTouch, studentNote).ConfigureAwait(false);

        return booking;
    }
}
