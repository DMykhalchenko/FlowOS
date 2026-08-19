// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Practitioner.Application.Queries;

public sealed record GetDisciplineMasteryQuery(IReadOnlyList<PlatformActorId> ActorIds);

// Discipline name → accumulated mastery units, per actor. The aura's practice axis reads this instead of
// approximating from a live occurrence-history query.
public sealed class GetDisciplineMasteryHandler
{
    private readonly IDisciplineMasteryRepository _repository;

    public GetDisciplineMasteryHandler(IDisciplineMasteryRepository repository) => _repository = repository;

    public async Task<IReadOnlyDictionary<PlatformActorId, IReadOnlyDictionary<string, int>>> HandleAsync(
        GetDisciplineMasteryQuery query,
        CancellationToken cancellationToken)
    {
        var masteries = await _repository.FindByActorsAsync(query.ActorIds, cancellationToken).ConfigureAwait(false);

        return masteries.ToDictionary(
            m => m.ActorId,
            m => (IReadOnlyDictionary<string, int>)m.Units.ToDictionary(u => u.DisciplineName, u => u.Units));
    }
}
