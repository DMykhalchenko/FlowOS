// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Scheduling;

// DEC-405 (#10302) — cancelling a class whose paid bookings each got a chosen outcome. Web is the composition
// root, so it is the one place holding both Scheduling's and Booking's vocabulary. The order is the point:
// (1) the slot is read through the same authorisation the cancellation itself uses, so a caller who may not
// cancel this class cannot write outcomes onto its bookings; (2) the choices are saved on the bookings; (3) only
// then the class is cancelled, and ClassCancelled's consumer cancels each booking carrying its choice. If the
// cancellation then fails the choices stay on live bookings, which is harmless — they are read only by that
// consumer — and a retry overwrites them.
public sealed class CancelClassWithOutcomesService
{
    private readonly GetSlotForEditHandler _authorise;
    private readonly ChooseClassCancelOutcomesHandler _choose;
    private readonly CancelSlotHandler _cancel;

    public CancelClassWithOutcomesService(
        GetSlotForEditHandler authorise, ChooseClassCancelOutcomesHandler choose, CancelSlotHandler cancel)
    {
        _authorise = authorise;
        _choose = choose;
        _cancel = cancel;
    }

    public async Task CancelAsync(
        TenantId? tenantId,
        ScheduleSlotId slotId,
        string reasonCode,
        PlatformActorId? requestingActorId,
        IReadOnlyDictionary<BookingId, ClassCancelOutcome> outcomes,
        CancellationToken cancellationToken)
    {
        // Null = missing, not yours, or a draft with no time: all three look the same to the caller, as the edit read does.
        _ = await _authorise.HandleAsync(new GetSlotForEditQuery(tenantId, slotId, requestingActorId), cancellationToken)
                .ConfigureAwait(false)
            ?? throw new InvalidOperationException("schedule.slot_not_found");

        await _choose.HandleAsync(
                new ChooseClassCancelOutcomesCommand(tenantId, new SlotId(slotId.Value), outcomes), cancellationToken)
            .ConfigureAwait(false);

        await _cancel.HandleAsync(new CancelSlotCommand(tenantId, slotId, reasonCode, requestingActorId), cancellationToken)
            .ConfigureAwait(false);
    }
}
