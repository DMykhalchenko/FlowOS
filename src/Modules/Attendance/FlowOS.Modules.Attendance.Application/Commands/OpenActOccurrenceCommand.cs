using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.Entities;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Application.Commands;

public sealed record OpenActOccurrenceCommand(TenantId TenantId, SlotId SlotId, TrustSubjectRef HostSubject, string? Discipline = null);

public sealed record OpenActOccurrenceResult(Guid OccurrenceId);

public sealed class OpenActOccurrenceHandler
{
    private readonly IActOccurrenceRepository _repository;

    public OpenActOccurrenceHandler(IActOccurrenceRepository repository) => _repository = repository;

    public async Task<OpenActOccurrenceResult> HandleAsync(OpenActOccurrenceCommand command, CancellationToken cancellationToken)
    {
        var existing = await _repository.FindBySlotAsync(command.SlotId, command.TenantId, cancellationToken).ConfigureAwait(false);
        if (existing is not null)
            throw new InvalidOperationException("act.occurrence_already_open");

        var occurrence = ActOccurrence.Open(command.TenantId, command.SlotId, command.HostSubject, command.Discipline);
        await _repository.AddAsync(occurrence, cancellationToken).ConfigureAwait(false);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return new OpenActOccurrenceResult(occurrence.Id.Value);
    }
}
