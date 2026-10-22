// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Queries;

// DEC-377 / #8294 — person · occurrence relations. Actor-scoped (IPlatformOwned): no tenant argument anywhere.
public interface IPersonOccurrenceRelationRepository
{
    // Consults the change tracker before the database: the outbox drain shares one context across its handlers, so a row
    // added by an earlier handler and not yet saved must still be found.
    Task<PersonOccurrenceRelation?> FindAsync(PlatformActorId actorId, ScheduleSlotId slotId, CancellationToken cancellationToken);

    // False when another drain wrote the same (person, occurrence) first — the outbox is at least once, so the caller
    // then finds that row and adds its flag to it.
    Task<bool> TryAddAsync(PersonOccurrenceRelation relation, CancellationToken cancellationToken);

    Task<IReadOnlyList<PersonOccurrenceRelation>> ListBySlotAsync(ScheduleSlotId slotId, CancellationToken cancellationToken);

    // «Календар» and «Актуальне»: one query by person and period, served by the (person, start) index.
    Task<IReadOnlyList<PersonOccurrenceRelation>> ListByActorAndPeriodAsync(PlatformActorId actorId, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken);

    Task<IReadOnlyList<PersonOccurrenceRelation>> ListByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken);

    // The coming published classes an instructor leads (drafts and cancelled ones are nobody's class).
    Task<IReadOnlyList<ScheduleSlotId>> ListComingSlotIdsLedByAsync(StudioInstructorId instructorId, DateTimeOffset fromUtc, CancellationToken cancellationToken);

    void Remove(PersonOccurrenceRelation relation);

    // The start of the slot, in any tenant or none; null when the slot does not exist (then there is nothing to relate to).
    Task<DateTimeOffset?> GetSlotStartUtcAsync(ScheduleSlotId slotId, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
