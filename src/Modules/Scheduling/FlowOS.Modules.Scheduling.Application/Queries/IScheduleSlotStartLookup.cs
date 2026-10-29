// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Queries;

// When a class begins, for each of a SET of slot ids, in one round-trip and across tenants — the sibling of IScheduleSlotTitleLookup, with the same precondition: the ids come from
// rows the caller was ALREADY allowed to read (the person's own action items), never from a request. «Потребує дії» names the time of the CLASS first in a row whose item carries only
// a deadline (an unpaid booking: «15:00 Хатха · … · до 14:30», bug #9021). A slot that does not exist is absent from the result.
public interface IScheduleSlotStartLookup
{
    Task<IReadOnlyDictionary<ScheduleSlotId, DateTimeOffset>> GetStartsAsync(
        IReadOnlyCollection<ScheduleSlotId> ids, CancellationToken cancellationToken);
}
