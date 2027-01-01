// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Application.Commands;

// DEC-148 rule 2 (#6362) — the conductor asks a walk-in to pay. Must be saved BEFORE the order or any checkout
// exists: from then on money can land for this part, and the part must still be there when it does.
public sealed record RecordOwnPaymentRequestedCommand(
    TenantId TenantId,
    ParticipantPartId PartId,
    TrustSubjectRef RequestedBy,
    DateTimeOffset Now,
    bool ActingAsHost = false);

public sealed class RecordOwnPaymentRequestedHandler
{
    private readonly IActOccurrenceRepository _repository;

    public RecordOwnPaymentRequestedHandler(IActOccurrenceRepository repository) => _repository = repository;

    public async Task<ActOccurrence> HandleAsync(RecordOwnPaymentRequestedCommand command, CancellationToken cancellationToken)
    {
        var occurrence = await _repository.FindByPartAsync(command.PartId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("act.no_expected_part_for_subject");

        occurrence.RecordOwnPaymentRequested(command.PartId, command.RequestedBy, command.Now, command.ActingAsHost);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return occurrence;
    }
}
