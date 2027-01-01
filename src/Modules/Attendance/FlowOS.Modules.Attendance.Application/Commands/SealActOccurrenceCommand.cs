// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.Events;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Application.Commands;

// DEC-147 (#6362) — SealedBy is the person pressing «Завершити заняття»; the aggregate refuses anyone but the conductor.
public sealed record SealActOccurrenceCommand(TenantId? TenantId, ActOccurrenceId OccurrenceId, TrustSubjectRef SealedBy, bool ActingAsHost = false);

// #4378 — the TrustEdgeEligibilityRaised events this seal raised, captured off the aggregate BEFORE
// SaveChangesAsync (DomainEventOutboxInterceptor.Drain clears them inside SaveChanges). The Web-layer
// caller composes these into TrustLedger.AppendActEntry synchronously, in the same participant-
// initiated request — never via the outbox (inv 3, TrustLedgerGuardTests; see TrustEligibilityLedgerComposer).
public sealed record SealActOccurrenceResult(IReadOnlyList<TrustEdgeEligibilityRaised> RaisedEligibilities);

public sealed class SealActOccurrenceHandler
{
    private readonly IActOccurrenceRepository _repository;
    private readonly IPresenceProof _presenceProof;
    private readonly ISealedVisitConsumptionPort _visitConsumption;
    private readonly IClassClosedNotificationPort _closedNotification;
    private readonly TimeProvider _clock;

    // #3120 — the consumption port is REQUIRED, not an optional parameter defaulting to null. That
    // default is precisely how the previous gap stayed invisible: a call site that omits it compiles,
    // runs, and silently spends nothing, so there is no error anywhere to notice.
    //
    // What "required" actually buys, stated precisely rather than optimistically: a lost registration
    // makes this handler UNRESOLVABLE, so the seal fails visibly and the class does not close — instead
    // of closing while quietly charging nobody. Note it is NOT a startup failure outside Development:
    // ValidateOnBuild defaults on only there, so in staging/production the throw lands on the first
    // seal. Loud and fail-closed, but at first use, not at boot.
    public SealActOccurrenceHandler(
        IActOccurrenceRepository repository,
        IPresenceProof presenceProof,
        ISealedVisitConsumptionPort visitConsumption,
        IClassClosedNotificationPort closedNotification,
        TimeProvider? clock = null)
    {
        _clock = clock ?? TimeProvider.System;
        _repository = repository;
        _presenceProof = presenceProof;
        _visitConsumption = visitConsumption;
        _closedNotification = closedNotification;
    }

    public async Task<SealActOccurrenceResult> HandleAsync(SealActOccurrenceCommand command, CancellationToken cancellationToken)
    {
        // #8652 — a concurrent writer that committed first makes our save throw ActOccurrenceConflict; run again from a fresh load.
        // Only the load-seal-save is inside the retry: the consumption and the notification below must run once, after it.
        var (occurrence, raisedEligibilities) = await ActOccurrenceConflict.RunAsync(() => SealAsync(command, cancellationToken)).ConfigureAwait(false);

        var failedDraws = await _visitConsumption
            .ConsumeAsync(command.TenantId, occurrence.SlotId.Value, occurrence.ExpectedEndAt, SealedPresences.Of(occurrence), cancellationToken)
            .ConfigureAwait(false);

        // #3145 — prompt every participant to the closing form after the seal is durable. #3164 — slotId
        // lets the Web adapter also reach the slot's confirmed bookers who never got a part.
        await _closedNotification
            .NotifyClosedAsync(command.TenantId, occurrence.Id.Value, occurrence.SlotId.Value, ParticipantActorIds.Of(occurrence), ParticipantActorIds.PresentOf(occurrence), cancellationToken)
            .ConfigureAwait(false);

        // #8656 — after the closing prompt, so a failure to record cannot drop it: the seal and the prompt stand either way.
        await FailedVisitDraws.RecordAsync(_repository, occurrence, command.TenantId, failedDraws, cancellationToken).ConfigureAwait(false);

        return new SealActOccurrenceResult(raisedEligibilities);
    }

    private async Task<(ActOccurrence Occurrence, List<TrustEdgeEligibilityRaised> Raised)> SealAsync(SealActOccurrenceCommand command, CancellationToken cancellationToken)
    {
        var occurrence = await _repository.FindAsync(command.OccurrenceId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("act.occurrence_not_found");

        occurrence.Seal(command.SealedBy, _presenceProof, _clock.GetUtcNow(), command.ActingAsHost);

        // Captured before SaveChangesAsync, which clears the aggregate's DomainEvents as it drains them
        // to the outbox (#4378 — see SealActOccurrenceResult).
        var raisedEligibilities = occurrence.DomainEvents.OfType<TrustEdgeEligibilityRaised>().ToList();

        // #8662 — the edges are NOT marked composed here: the Web-layer caller (AttendanceAdminClient.SealOccurrenceForSlotAsync)
        // composes raisedEligibilities into the ledger right after this handler returns and marks each one only once its
        // append has taken it (MarkLedgerEdgesComposedHandler). Marked in this save they would be lost when the append failed.
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return (occurrence, raisedEligibilities);
    }
}
