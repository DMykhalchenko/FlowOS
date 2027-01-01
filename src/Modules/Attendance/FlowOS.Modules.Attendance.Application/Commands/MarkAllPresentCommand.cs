// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Application.Commands;

// #7327 (D14-T5) - «Усі прийшли»: marks every student still waiting for an answer present, in one transaction. `RecordedBy` is the
// conductor (the aggregate refuses anyone else, DEC-147) and the tenant comes from the signed-in session, never from a request field.
// Returns how many it marked: zero is a valid answer (everyone was already answered), not an error, so pressing the button twice is safe.
public sealed record MarkAllPresentCommand(TenantId? TenantId, ActOccurrenceId OccurrenceId, TrustSubjectRef RecordedBy, bool ActingAsHost = false);

public sealed class MarkAllPresentHandler
{
    private readonly IActOccurrenceRepository _repository;

    public MarkAllPresentHandler(IActOccurrenceRepository repository) => _repository = repository;

    public async Task<int> HandleAsync(MarkAllPresentCommand command, CancellationToken cancellationToken)
    {
        var occurrence = await _repository.FindAsync(command.OccurrenceId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("act.occurrence_not_found");

        var marked = occurrence.RecordAllStudentsPresent(command.RecordedBy, command.ActingAsHost);
        if (marked > 0)
            await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return marked;
    }
}
