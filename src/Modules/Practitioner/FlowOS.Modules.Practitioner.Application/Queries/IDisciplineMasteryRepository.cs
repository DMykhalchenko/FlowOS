// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.Mastery;

namespace FlowOS.Modules.Practitioner.Application.Queries;

public interface IDisciplineMasteryRepository
{
    Task<DisciplineMastery?> FindByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken);
    Task<IReadOnlyList<DisciplineMastery>> FindByActorsAsync(IReadOnlyList<PlatformActorId> actorIds, CancellationToken cancellationToken);
    Task AddAsync(DisciplineMastery mastery, CancellationToken cancellationToken);
    Task<bool> HasCreditedOccurrenceAsync(PlatformActorId actorId, MasteryOccurrenceRef occurrenceRef, CancellationToken cancellationToken);
    Task AddOccurrenceCreditAsync(MasteryOccurrenceCredit credit, CancellationToken cancellationToken);
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
