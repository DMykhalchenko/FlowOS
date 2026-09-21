// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Hiding;

namespace FlowOS.Modules.Platform.Application.Hiding;

/// <summary>
/// The tracked hiding row of one person. Shares the unit of work with the operator audit trail (ADR-0022),
/// so <see cref="SaveChangesAsync"/> commits the change, its outbox event and its audit entry together or none.
/// </summary>
public interface ISubjectHidingStore
{
    Task<SubjectHiding?> FindAsync(PlatformActorId actorId, CancellationToken cancellationToken);

    void Add(SubjectHiding hiding);

    /// <summary>Which of these people are hidden from the catalogue right now. A person with no row is not.</summary>
    Task<IReadOnlySet<Guid>> CatalogueHiddenAmongAsync(IReadOnlyCollection<Guid> actorIds, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
