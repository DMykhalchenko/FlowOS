// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.Events;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Application.Commands;

// #4385 — the deferred-settlement command. Unlike SealActOccurrenceCommand /
// SelfAttestAfterSealCommand / JoinBySelfAttestCommand, this raises no presence change of its own: it
// exists for exactly the case none of those cover — a timeout-sealed occurrence whose Teacher<->Host
// edge has no visiting student to ride the eligibility on. Sealed-only (ReconcileLedgerEligibilities'
// own guard); idempotent — a call with nothing newly eligible returns an empty result.
public sealed record SettleTrustLedgerEdgesCommand(TenantId? TenantId, ActOccurrenceId OccurrenceId);

// #4378-style — the TrustEdgeEligibilityRaised events this settlement raised, captured before
// SaveChangesAsync clears them. The Web-layer caller composes these into TrustLedger.AppendActEntry
// synchronously, in the same participant-initiated request (inv 3, TrustLedgerGuardTests — see
// TrustEligibilityLedgerComposer).
public sealed record SettleTrustLedgerEdgesResult(IReadOnlyList<TrustEdgeEligibilityRaised> RaisedEligibilities);

public sealed class SettleTrustLedgerEdgesHandler
{
    private readonly IActOccurrenceRepository _repository;
    private readonly IPresenceProof _presenceProof;

    public SettleTrustLedgerEdgesHandler(IActOccurrenceRepository repository, IPresenceProof presenceProof)
    {
        _repository = repository;
        _presenceProof = presenceProof;
    }

    public async Task<SettleTrustLedgerEdgesResult> HandleAsync(SettleTrustLedgerEdgesCommand command, CancellationToken cancellationToken)
    {
        var occurrence = await _repository.FindAsync(command.OccurrenceId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("act.occurrence_not_found");

        var raised = occurrence.ReconcileLedgerEligibilities(_presenceProof);
        if (raised.Count > 0)
            await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return new SettleTrustLedgerEdgesResult(raised);
    }
}
