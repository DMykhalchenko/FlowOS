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

    public SealActOccurrenceHandler(IActOccurrenceRepository repository, IPresenceProof presenceProof)
    {
        _repository = repository;
        _presenceProof = presenceProof;
    }

    public async Task HandleAsync(SealActOccurrenceCommand command, CancellationToken cancellationToken)
    {
        var occurrence = await _repository.FindAsync(command.OccurrenceId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("act.occurrence_not_found");

        occurrence.Seal(_presenceProof);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
