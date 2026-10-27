// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Application.Commands;

// DEC-059 (variant C) — the system-issued counterpart to SealActOccurrenceCommand, invoked only by
// OccurrenceTimeoutService after the 24h grace window when the host never confirmed. Distinct from the
// host command at the API surface (never reachable from a user action) — which command ran IS the audit
// signal for "sealed by system", so no separate flag is needed on the command itself.
public sealed record TimeoutSealActOccurrenceCommand(TenantId? TenantId, ActOccurrenceId OccurrenceId);

public sealed class TimeoutSealActOccurrenceHandler
{
    private readonly IActOccurrenceRepository _repository;
    private readonly IPresenceProof _presenceProof;
    private readonly ISealedVisitConsumptionPort _visitConsumption;
    private readonly IClassClosedNotificationPort _closedNotification;

    // #3120 — required for the same reason as on the host handler, and this is the path where an optional
    // one would have hurt most: nobody watches a timeout seal, so a silently-null port here would stop
    // the studio being paid for every class its host never confirmed, with nothing to notice.
    public TimeoutSealActOccurrenceHandler(
        IActOccurrenceRepository repository,
        IPresenceProof presenceProof,
        ISealedVisitConsumptionPort visitConsumption,
        IClassClosedNotificationPort closedNotification)
    {
        _repository = repository;
        _presenceProof = presenceProof;
        _visitConsumption = visitConsumption;
        _closedNotification = closedNotification;
    }

    public async Task HandleAsync(TimeoutSealActOccurrenceCommand command, CancellationToken cancellationToken)
    {
        // #8652 — the host's «Завершити» can commit between our load and our save; the loser's save throws ActOccurrenceConflict
        // and the run-again path reloads the winner's sealed occurrence. A class the host sealed first is exactly what this
        // sweep wanted, so that outcome ends quietly instead of reading as a failed timeout seal.
        ActOccurrence occurrence;
        try
        {
            occurrence = await ActOccurrenceConflict.RunAsync(() => SealAsync(command, cancellationToken)).ConfigureAwait(false);
        }
        catch (InvalidOperationException ex) when (ex.Message == "act.occurrence_already_sealed")
        {
            return;
        }

        // Only parts a host actually marked Present survive the resolve above, so this charges for
        // recorded attendance and never for a class that simply timed out.
        //
        // DEC-364 item 4 — a studio-less class has no tenant to consume a visit in and no tenant CRM to write into (INV-REL-002), so the visit
        // consumption is skipped; the seal above stands.
        IReadOnlyList<FailedVisitDraw> failedDraws = [];
        if (command.TenantId is { } tenantId)
        {
            failedDraws = await _visitConsumption
                .ConsumeAsync(tenantId, occurrence.SlotId.Value, occurrence.ExpectedEndAt, SealedPresences.Of(occurrence), cancellationToken)
                .ConfigureAwait(false);
        }

        // #3145 — the timeout close is exactly when the prompt matters most: no host was there to tell
        // anyone the class is over and awaiting their confirmation. #3164 — and this is the path that
        // produces NO student parts, so slotId is what reaches the confirmed bookers who never checked in.
        await _closedNotification
            .NotifyClosedAsync(command.TenantId, occurrence.Id.Value, occurrence.SlotId.Value, ParticipantActorIds.Of(occurrence), ParticipantActorIds.PresentOf(occurrence), cancellationToken)
            .ConfigureAwait(false);

        // #8656 — after the closing prompt, so a failure to record cannot drop it: the seal and the prompt stand either way.
        if (command.TenantId is { } failedTenant)
            await FailedVisitDraws.RecordAsync(_repository, occurrence, failedTenant, failedDraws, cancellationToken).ConfigureAwait(false);
    }

    private async Task<ActOccurrence> SealAsync(TimeoutSealActOccurrenceCommand command, CancellationToken cancellationToken)
    {
        var occurrence = await _repository.FindAsync(command.OccurrenceId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("act.occurrence_not_found");

        // Decomposed transactionally within one handler (DEC-059 variant C) — resolve Pending→NotFulfilled
        // (a recorded fact, never a trust evaluation — invariant 3), then seal, then a single SaveChanges.
        occurrence.ResolvePendingPartsAsNotFulfilled();
        occurrence.SealOnTimeout(_presenceProof);

        // #4385 — deliberately NOT occurrence.MarkLedgerEdgesComposed(...) here. This handler has no
        // sanctioned path to compose Seal()'s raised TrustEdgeEligibilityRaised events into
        // TrustLedger.AppendActEntry (inv 3 — TrustLedgerGuardTests forbids a background caller from
        // ever reaching it), so any edge Seal() just raised (e.g. a Teacher<->Host edge with no visiting
        // student) stays UNCOMPOSED — exactly what makes it visible to a later
        // ActOccurrence.PendingLedgerEdges / ReconcileLedgerEligibilities call, the deferred-settlement
        // path a host's own sealed-roster reopen triggers (AttendanceAdminClient.GetRosterForSlotAsync).
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return occurrence;
    }
}
