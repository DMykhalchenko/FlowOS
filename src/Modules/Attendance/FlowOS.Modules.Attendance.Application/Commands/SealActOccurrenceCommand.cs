using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Application.Commands;

public sealed record SealActOccurrenceCommand(TenantId TenantId, ActOccurrenceId OccurrenceId);

public sealed class SealActOccurrenceHandler
{
    private readonly IActOccurrenceRepository _repository;
    private readonly IPresenceProof _presenceProof;
    private readonly ISealedVisitConsumptionPort _visitConsumption;

    // #3120 — the consumption port is REQUIRED, not an optional parameter defaulting to null. That
    // default is precisely how the previous gap stayed invisible: a call site that omits it compiles,
    // runs, and silently spends nothing, so there is no error anywhere to notice. A missing
    // registration must break composition loudly instead of quietly stopping the studio being paid.
    public SealActOccurrenceHandler(
        IActOccurrenceRepository repository,
        IPresenceProof presenceProof,
        ISealedVisitConsumptionPort visitConsumption)
    {
        _repository = repository;
        _presenceProof = presenceProof;
        _visitConsumption = visitConsumption;
    }

    public async Task HandleAsync(SealActOccurrenceCommand command, CancellationToken cancellationToken)
    {
        var occurrence = await _repository.FindAsync(command.OccurrenceId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("act.occurrence_not_found");

        occurrence.Seal(_presenceProof);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        await _visitConsumption
            .ConsumeAsync(command.TenantId, occurrence.SlotId.Value, SealedPresences.Of(occurrence), cancellationToken)
            .ConfigureAwait(false);
    }
}
