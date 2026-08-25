// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.Integrations;

namespace FlowOS.Modules.Practitioner.Application.Queries;

public interface IPractitionerCalendarBusyBlockRepository
{
    // Every busy block for this actor overlapping [from, to) — actor-scoped (IPlatformOwned), not
    // integration-scoped, since the caller (conflict detection) knows the practitioner, not the row.
    Task<IReadOnlyList<PractitionerCalendarBusyBlock>> GetByActorAndWindowAsync(
        PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);

    // #4435 — dedup/upsert, not a naive append: every existing row for this integration whose range
    // falls inside [windowStart, windowEnd) is replaced by `fresh` in one unit, so a block Google no
    // longer reports (the personal event was deleted/moved) disappears on the next pull rather than
    // accumulating forever, and a redelivered/overlapping run never double-counts the same interval.
    Task ReplaceWindowAsync(
        PractitionerIntegrationId practitionerIntegrationId, DateTimeOffset windowStart, DateTimeOffset windowEnd,
        IReadOnlyList<PractitionerCalendarBusyBlock> fresh, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
