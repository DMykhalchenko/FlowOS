using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Application.Commands;

public sealed record RecordPartNotFulfilledCommand(
    TenantId TenantId,
    ActOccurrenceId OccurrenceId,
    ActRole Role,
    TrustSubjectRef? Subject = null);

public sealed class RecordPartNotFulfilledHandler
{
    private readonly IActOccurrenceRepository _repository;

    public RecordPartNotFulfilledHandler(IActOccurrenceRepository repository) => _repository = repository;

    public async Task HandleAsync(RecordPartNotFulfilledCommand command, CancellationToken cancellationToken)
    {
        var occurrence = await _repository.FindAsync(command.OccurrenceId, command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("act.occurrence_not_found");

        occurrence.RecordPartNotFulfilled(command.Role, command.Subject);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
