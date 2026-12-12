// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.Events;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Application.Commands;

// #8662 — the composing (Web) layer records an edge as composed only after TrustLedger.AppendActEntry has taken it
// (appended, or sanction-withheld). Marked in the save that raised it, an edge was lost for good when its append then failed.
public sealed record MarkLedgerEdgesComposedCommand(TenantId? TenantId, ActOccurrenceId OccurrenceId, IReadOnlyList<TrustEdgeEligibilityRaised> Edges);

public sealed class MarkLedgerEdgesComposedHandler
{
    private readonly IActOccurrenceRepository _repository;

    public MarkLedgerEdgesComposedHandler(IActOccurrenceRepository repository) => _repository = repository;

    // A fresh load per attempt: another writer (a self-attest, the sweep) may have committed the row since the seal.
    public Task HandleAsync(MarkLedgerEdgesComposedCommand command, CancellationToken cancellationToken)
        => ActOccurrenceConflict.RunAsync(async () =>
        {
            var occurrence = await _repository.FindAsync(command.OccurrenceId, command.TenantId, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("act.occurrence_not_found");

            occurrence.MarkLedgerEdgesComposed(command.Edges);
            await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return true;
        });
}
