using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Application.Commands;

// DEC-059 (variant C) — the system-issued counterpart to SealActOccurrenceCommand, invoked only by
// OccurrenceTimeoutService after the 24h grace window when the host never confirmed. Distinct from the
// host command at the API surface (never reachable from a user action) — which command ran IS the audit
// signal for "sealed by system", so no separate flag is needed on the command itself.
public sealed record TimeoutSealActOccurrenceCommand(TenantId TenantId, ActOccurrenceId OccurrenceId);

public sealed class TimeoutSealActOccurrenceHandler
{
    private readonly IActOccurrenceRepository _repository;
    private readonly IPresenceProof _presenceProof;

    public TimeoutSealActOccurrenceHandler(IActOccurrenceRepository repository, IPresenceProof presenceProof)
    {
        _repository = repository;
        _presenceProof = presenceProof;
    }

    public async Task HandleAsync(TimeoutSealActOccurrenceCommand command, CancellationToken cancellationToken)
    {
        var occurrence = await _repository.FindAsync(command.OccurrenceId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("act.occurrence_not_found");

        // Decomposed transactionally within one handler (DEC-059 variant C) — resolve Pending→NotFulfilled
        // (a recorded fact, never a trust evaluation — invariant 3), then seal, then a single SaveChanges.
        occurrence.ResolvePendingPartsAsNotFulfilled();
        occurrence.Seal(_presenceProof);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
