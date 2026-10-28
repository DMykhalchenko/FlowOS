// SPDX-License-Identifier: Apache-2.0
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
        var occurrenceRef = MasteryOccurrenceRef.From(command.OccurrenceRef);

        // Outbox delivery is at-least-once, so this WILL sometimes see the same occurrence twice (and a class of several parts credits each of its practices through here, once each). The read
        // is the cheap path that avoids the write; it is NOT the guarantee — two concurrent deliveries can
        // both land here and both see false. The unique index on (ActorId, OccurrenceRef, DisciplineKey) refuses the
        // second, and the drainer retries the message rather than double-counting.
        if (await _repository.HasCreditedOccurrenceAsync(command.ActorId, occurrenceRef, command.DisciplineName, cancellationToken).ConfigureAwait(false))
            return;

        var mastery = await _repository.FindByActorAsync(command.ActorId, cancellationToken).ConfigureAwait(false);
        if (mastery is null)
        {
            mastery = DisciplineMastery.Open(command.ActorId);
            await _repository.AddAsync(mastery, cancellationToken).ConfigureAwait(false);
        }

        var now = DateTimeOffset.UtcNow;
        mastery.RecordCompletedOccurrence(occurrenceRef, command.DisciplineName, now);

        await _repository.AddOccurrenceCreditAsync(
            new MasteryOccurrenceCredit(command.ActorId, occurrenceRef, command.DisciplineName, now),
            cancellationToken).ConfigureAwait(false);

        // The credit and the unit increment share one SaveChanges, so a crash cannot leave a counted
        // occurrence uncredited or a credit without its increment.
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
