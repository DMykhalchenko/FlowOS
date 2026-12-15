// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Scheduling.Application.Queries;

// The soonest class AFTER `after` among a known set of slot ids that a PRACTITIONER owns (DEC-276 G2: the owner of the slot, not the tenant of the place), skipping a draft and a cancelled
// one. «Наступне» on the card of a teacher's student (DEC-392) is the first reader: the slot ids come from the student's own bookings, so the teacher sees a class only if it is theirs and the
// student is booked on it.
//
// CROSS-TENANT BY DESIGN, safe on the same precondition as ISlotOriginReader: the ids come from rows the caller was already allowed to read, never from a request.
public interface IOwnedUpcomingClassReader
{
    Task<OwnedUpcomingClass?> GetSoonestAsync(PlatformActorId owner, IReadOnlyCollection<Guid> slotIds, DateTimeOffset after, CancellationToken cancellationToken);
}

// Place is the class's own address or hall line («Простір Дихання»); Online is any class with a room link (online or hybrid). Both trailing and defaulted: a caller that builds one without them is unchanged.
public sealed record OwnedUpcomingClass(Guid SlotId, string Title, DateTimeOffset StartUtc, string? Place = null, bool Online = false);
