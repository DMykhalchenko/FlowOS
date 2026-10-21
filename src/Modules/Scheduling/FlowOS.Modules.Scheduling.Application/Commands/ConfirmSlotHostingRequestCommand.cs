// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Commands;

// Only the TARGET studio confirms: the request is tenant-owned by the studio, so the tenant scope is that
// enforcement and the application layer must not offer this to the requester. The studio assigns one of its OWN
// halls here (owner decision 2026-10-20); an online class takes none. HallId is null for an online class, and for
// an in-person class the studio's default space is used when none is named (every studio has one).
public sealed record ConfirmSlotHostingRequestCommand(TenantId StudioTenant, SlotHostingRequestId RequestId, HallId? HallId = null);

public sealed class ConfirmSlotHostingRequestHandler
{
    private readonly ISlotHostingRequestRepository _requests;
    private readonly IScheduleSlotRepository _slots;
    private readonly IHallRepository _halls;
    private readonly TimeProvider _clock;

    public ConfirmSlotHostingRequestHandler(
        ISlotHostingRequestRepository requests,
        IScheduleSlotRepository slots,
        IHallRepository halls,
        TimeProvider clock)
    {
        _requests = requests;
        _slots = slots;
        _halls = halls;
        _clock = clock;
    }

    // One unit of work: mint the published slot (ScheduleSlot.CreateHostedClass — the ONE door that accepts a
    // HostStudio organiser), open it for booking, then record the confirmation on the request. Both the new slot
    // and the updated request persist in a single SaveChanges because both repositories share the circuit's
    // SchedulingDbContext, so the slot enters the studio's schedule iff the confirmation commits (DoD#1).
    public async Task HandleAsync(ConfirmSlotHostingRequestCommand command, CancellationToken cancellationToken)
    {
        var request = await _requests.FindAsync(command.StudioTenant, command.RequestId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("slot_hosting.not_found");

        var now = _clock.GetUtcNow();

        // Resolve the studio's own hall for an in-person class: the named one, or the studio's default space when
        // none is named. An online class is defined by its link and takes no hall.
        Domain.Entities.Hall? hall = request.Format == ClassFormat.Online
            ? null
            : await ResolveSpaceAsync(command.StudioTenant, command.HallId, cancellationToken).ConfigureAwait(false);

        // The hall is fixed HERE, so the availability rule every path that fixes (hall, time) runs here too (#3352, review of #8243): the sheet's «вільний» is advisory and may be older than the click, and two
        // requests for one evening, or a class made by hand in between, must not put two live classes in one hall. An online class has no hall and so nothing to clash on (#6978).
        if (hall is not null)
            await SlotAvailabilityGuard.EnsureAvailableAsync(_slots, command.StudioTenant, request.ProposedRange.StartUtc, request.ProposedRange.EndUtc, hall.Id, null, null, cancellationToken)
                .ConfigureAwait(false);

        var slot = ScheduleSlot.CreateHostedClass(
            command.StudioTenant,
            request.RequesterActorId,
            request.Title,
            request.ProposedRange,
            request.Capacity,
            request.Discipline,
            hall?.Id,
            hall?.Capacity,
            request.PriceKopecks,
            request.Description,
            request.CoverImageUrl,
            request.EventType,
            location: hall?.Name,
            request.ByInvitation,
            request.Format,
            request.MeetingLink,
            request.PaymentTerms,
            now);

        slot.OpenBooking();

        await _slots.AddAsync(slot, cancellationToken).ConfigureAwait(false);

        request.Confirm(slot.Id, now);

        await _requests.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    // The named hall, or — when the studio confirmed an in-person class without naming one — the first of the
    // studio's halls (GetByTenantAsync orders by name; there is no "primary hall" concept to prefer). This is the
    // same fallback CreateScheduleSlotHandler.ResolveSpaceAsync uses, kept identical on purpose; the studio's
    // confirm surface (#7431) is where a hall is chosen deliberately, and naming one here is the ordinary path.
    // A studio always has at least one hall (created with it, #2534); if it somehow has none, say so plainly
    // rather than confirm a class that happens nowhere. CreateHostedClass then refuses a hall too small for the
    // request's capacity (schedule.slot_capacity_exceeds_hall) — a real domain refusal the confirm surface avoids
    // by offering halls that fit.
    private async Task<Domain.Entities.Hall> ResolveSpaceAsync(TenantId studioTenant, HallId? hallId, CancellationToken cancellationToken)
    {
        if (hallId is { } id)
            return await _halls.FindAsync(id, studioTenant, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("schedule.hall_not_found");

        var spaces = await _halls.GetByTenantAsync(studioTenant, cancellationToken).ConfigureAwait(false);
        return spaces.Count > 0
            ? spaces[0]
            : throw new InvalidOperationException("schedule.studio_has_no_space");
    }
}
