// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Queries;

// When a class ends, for each of a SET of slot ids, in one round-trip and across tenants — the sibling of IScheduleSlotStartLookup, with the same precondition: the ids come from
// rows the caller was ALREADY allowed to read (open action items), never from a request. A slot that does not exist is absent from the result.
public interface IScheduleSlotEndLookup
{
    Task<IReadOnlyDictionary<ScheduleSlotId, DateTimeOffset>> GetEndsAsync(
        IReadOnlyCollection<ScheduleSlotId> ids, CancellationToken cancellationToken);
}
