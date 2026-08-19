// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Mastery;

namespace FlowOS.Modules.Practitioner.Application.Commands;

public sealed record GrantDisciplineBaseMasteryCommand(
    PlatformActorId ActorId,
    IReadOnlyList<string> DisciplineNames);

public sealed class GrantDisciplineBaseMasteryHandler
{
    private readonly IDisciplineMasteryRepository _repository;

    public GrantDisciplineBaseMasteryHandler(IDisciplineMasteryRepository repository) => _repository = repository;

    public async Task HandleAsync(GrantDisciplineBaseMasteryCommand command, CancellationToken cancellationToken)
    {
        if (command.DisciplineNames.Count == 0)
            return;

        var mastery = await _repository.FindByActorAsync(command.ActorId, cancellationToken).ConfigureAwait(false);
        if (mastery is null)
        {
            mastery = DisciplineMastery.Open(command.ActorId);
            await _repository.AddAsync(mastery, cancellationToken).ConfigureAwait(false);
        }

        var now = DateTimeOffset.UtcNow;
        foreach (var disciplineName in command.DisciplineNames)
            mastery.GrantBaseUnits(disciplineName, now);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
