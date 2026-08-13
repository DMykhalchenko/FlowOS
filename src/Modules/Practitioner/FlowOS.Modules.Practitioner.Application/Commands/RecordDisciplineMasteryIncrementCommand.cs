using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Mastery;

namespace FlowOS.Modules.Practitioner.Application.Commands;

public sealed record RecordDisciplineMasteryIncrementCommand(
    PlatformActorId ActorId,
    string DisciplineName,
    Guid OccurrenceRef);

public sealed class RecordDisciplineMasteryIncrementHandler
{
    private readonly IDisciplineMasteryRepository _repository;

    public RecordDisciplineMasteryIncrementHandler(IDisciplineMasteryRepository repository) => _repository = repository;

    public async Task HandleAsync(RecordDisciplineMasteryIncrementCommand command, CancellationToken cancellationToken)
    {
        var mastery = await _repository.FindByActorAsync(command.ActorId, cancellationToken).ConfigureAwait(false);
        if (mastery is null)
        {
            mastery = DisciplineMastery.Open(command.ActorId);
            await _repository.AddAsync(mastery, cancellationToken).ConfigureAwait(false);
        }

        mastery.RecordCompletedOccurrence(
            MasteryOccurrenceRef.From(command.OccurrenceRef),
            command.DisciplineName,
            DateTimeOffset.UtcNow);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
