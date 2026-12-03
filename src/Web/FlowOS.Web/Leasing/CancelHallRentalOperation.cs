// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.Rentals;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Leasing;

// What happens to the classes a teacher made inside a rented window when the rental is cancelled (DEC-236 item 2): one choice for ALL of them.
public enum RentalCancellationClassChoice
{
    // The ordinary cancellation of each class (the participants are told and refunded by the paths that already exist).
    CancelClasses = 0,

    // The classes stay, online, on the teacher's link (MoveOnline); the participants may leave with a full refund (#7385).
    MoveOnline = 1,
}

public sealed record CancelHallRentalOperationCommand(
    TenantId LandlordTenantId,
    HallRentalRequestId RequestId,
    RentalParty By,
    PlatformActorId? CallerActorId,
    RentalCancellationClassChoice Choice,
    string? MeetingLink = null,
    string ReasonCode = "cancelled");

// What the teacher is shown BEFORE choosing (DEC-237): the classes the choice reaches, and the money — the window is free to cancel, or the price stays.
public sealed record RentalCancellationPreview(
    int ClassCount, IReadOnlyList<Guid> ClassIds, bool IsFreeToCancel, long PriceKopecks, int FreeCancelHours);

// #7389 — "cancel a rental" as ONE operation, composed here because modules meet only through events and contracts. The order is DEC-236's: the classes first,
// then HallRentalCancelled — so the rent charge's free-cancel rule and every consumer of the cancellation see a rental whose classes are already settled.
//
// Idempotent end to end, so a repeat after a failure is safe: the classes are found by (hall, the teacher as owner, the window), so one already cancelled
// or already moved is no longer among them; a class moved with the same link is skipped by the move itself; and a request already cancelled is a
// no-op. Everything that can be refused for a reason the caller can fix — the link, the owner's online quota for ALL the weeks, who may do it — is
// checked before the first class is touched.
public sealed class CancelHallRentalOperation
{
    private readonly IHallRentalRequestRepository _requests;
    private readonly IScheduleSlotRepository _slots;
    private readonly MoveSlotOnlineHandler _move;
    private readonly CancelSlotHandler _cancelSlot;
    private readonly CancelHallRentalHandler _cancelRental;
    private readonly TimeProvider _clock;

    public CancelHallRentalOperation(
        IHallRentalRequestRepository requests,
        IScheduleSlotRepository slots,
        MoveSlotOnlineHandler move,
        CancelSlotHandler cancelSlot,
        CancelHallRentalHandler cancelRental,
        TimeProvider clock)
    {
        _requests = requests;
        _slots = slots;
        _move = move;
        _cancelSlot = cancelSlot;
        _cancelRental = cancelRental;
        _clock = clock;
    }

    public async Task<RentalCancellationPreview> PreviewAsync(
        TenantId landlordTenantId, HallRentalRequestId requestId, RentalParty by, PlatformActorId? callerActorId, CancellationToken cancellationToken)
    {
        var request = await LoadAsync(landlordTenantId, requestId, by, callerActorId, cancellationToken).ConfigureAwait(false);
        var classes = await ClassesInWindowAsync(request, cancellationToken).ConfigureAwait(false);

        // A landlord who cancels a confirmed rental is never charged for it (D18); the teacher keeps the price unless the window is free.
        var free = by == RentalParty.Landlord
            || RentalTerms.IsCancellationFree(request.FreeCancelHours, request.WindowStartUtc, _clock.GetUtcNow());

        return new RentalCancellationPreview(
            classes.Count, [.. classes.Select(c => c.Id.Value)], free, request.PriceKopecks ?? 0, request.FreeCancelHours);
    }

    public async Task HandleAsync(CancelHallRentalOperationCommand command, CancellationToken cancellationToken)
    {
        var request = await LoadAsync(command.LandlordTenantId, command.RequestId, command.By, command.CallerActorId, cancellationToken).ConfigureAwait(false);

        // A request that is already over has nothing left to do: the classes were settled before it was cancelled, in the same operation.
        if (request.Status is HallRentalStatus.Cancelled)
            return;

        // The studio cancelling a teacher's rental cannot put the teacher's class online: it has no link of the teacher's and no standing over their
        // account. Only the ordinary cancellation is the studio's to give.
        if (command.By == RentalParty.Landlord && command.Choice == RentalCancellationClassChoice.MoveOnline)
            throw new InvalidOperationException(FlowOS.BuildingBlocks.Application.Errors.DomainErrorCodes.HallRental.LandlordCannotMoveOnline);

        // #12077 — asked before the first class is touched: a window that has begun holds classes that may have started, and cancelling them one
        // save at a time would stop on the started one after the earlier ones were already cancelled. The rental's own refusal, not a Scheduling one.
        request.RequireCancellable(_clock.GetUtcNow());

        var classes = request.Status == HallRentalStatus.Confirmed
            ? await ClassesInWindowAsync(request, cancellationToken).ConfigureAwait(false)
            : [];

        if (classes.Count > 0)
        {
            if (command.Choice == RentalCancellationClassChoice.MoveOnline)
            {
                var link = command.MeetingLink ?? throw new InvalidOperationException("schedule.online_link_required");
                await _move
                    .HandleManyAsync([.. classes.Select(c => c.Id)], link, tenantId: null, command.CallerActorId, cancellationToken)
                    .ConfigureAwait(false);
            }
            else
            {
                foreach (var slot in classes)
                    await _cancelSlot
                        .HandleAsync(new CancelSlotCommand(command.LandlordTenantId, slot.Id, command.ReasonCode), cancellationToken)
                        .ConfigureAwait(false);
            }
        }

        await _cancelRental
            .HandleAsync(
                new CancelHallRentalCommand(command.LandlordTenantId, command.RequestId, command.By, command.CallerActorId, command.ReasonCode),
                cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task<HallRentalRequest> LoadAsync(
        TenantId landlordTenantId, HallRentalRequestId requestId, RentalParty by, PlatformActorId? callerActorId, CancellationToken cancellationToken)
    {
        var request = await _requests.FindAsync(landlordTenantId, requestId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("hall_rental.not_found");

        if (by == RentalParty.Requester && callerActorId != request.RequesterActorId)
            throw new InvalidOperationException("hall_rental.not_the_requester");

        return request;
    }

    // The teacher's live in-person classes of this hall that start inside the window (a class that starts at the very end belongs to the next hour).
    private async Task<IReadOnlyList<ScheduleSlot>> ClassesInWindowAsync(HallRentalRequest request, CancellationToken cancellationToken)
    {
        var owned = await _slots
            .GetOwnedOrLedInWindowAsync(request.RequesterActorId, [], request.WindowStartUtc, request.WindowEndUtc, cancellationToken)
            .ConfigureAwait(false);

        return
        [
            .. owned
                .Where(s => s.TenantId == request.TenantId
                         && s.HallId?.Value == request.HallId
                         && s.Format.HasPlace()
                         && s.Status != ScheduleSlotStatus.Cancelled
                         && s.ScheduledRange.StartUtc >= request.WindowStartUtc
                         && s.ScheduledRange.StartUtc < request.WindowEndUtc)
                .OrderBy(s => s.ScheduledRange.StartUtc),
        ];
    }
}
