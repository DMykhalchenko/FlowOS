// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Booking;

// #6523 Part 3 — the Blazor-Server-side counterpart of VenuelessBookingEndpoints.cs's own minimal-API
// route. NOT a self-HTTP-call to that endpoint: every other I*Client in src/Web (EventDetailClient,
// ScheduleAdminClient, ...) resolves its handlers directly from a per-operation DI scope rather than
// re-entering the app over HTTP, and this client follows the same convention — it replicates the
// endpoint's own guard order and error keys exactly (see below) rather than sharing code with it,
// because the endpoint is the door for a caller with no Blazor circuit (a raw HTTP client, a future
// bot integration); this door is for one that already has a DI scope and an authenticated
// ClaimsPrincipal on it. Keeping both readable independently was judged better than factoring a
// third, shared internal method neither caller could see in full at its own call site.
public interface IVenuelessBookingClient
{
    Task<VenuelessBookingDto> BookAsync(Guid slotId, PlatformActorId actorId, CancellationToken cancellationToken);
}

public sealed class VenuelessBookingClient : IVenuelessBookingClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public VenuelessBookingClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<VenuelessBookingDto> BookAsync(Guid slotId, PlatformActorId actorId, CancellationToken cancellationToken)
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
        // #7480 layer 2: the question is asked through the selector now; a leased-hall slot of a practitioner
        // (Actor route WITH a tenant) is still refused until the call points are switched (layer 4).
        var route = BookingRouteSelector.For(slot);
        if (route is not { Kind: BookingRouteKind.Actor, TenantOfPlace: null })
            throw new InvalidOperationException("booking.not_a_venueless_slot");

        if (!slot.IsBookableAt(DateTimeOffset.UtcNow))
            throw new InvalidOperationException("schedule.slot_not_bookable");

        // #3006 — asked before the attempt: the teacher of this class is refused a seat in it.
        var bookerIsSlotInstructor = await sp.GetRequiredService<IsActorSlotInstructorHandler>()
            .HandleAsync(new IsActorSlotInstructorQuery(slot.Id, actorId), cancellationToken).ConfigureAwait(false);

        var booking = await sp.GetRequiredService<CreateVenuelessBookingHandler>().HandleAsync(
            new CreateVenuelessBookingCommand(
                actorId,
                new SlotId(slotId),
                slot.Capacity ?? 0,
                bookerIsSlotInstructor,
                slot.ScheduledRange.StartUtc,
                SlotStatusIsBookingOpen: slot.Status == ScheduleSlotStatus.BookingOpen),
            cancellationToken).ConfigureAwait(false);

        return booking;
    }
}
