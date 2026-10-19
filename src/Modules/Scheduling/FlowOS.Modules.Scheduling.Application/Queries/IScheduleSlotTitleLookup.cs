// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Queries;

// The name of a class for each of a SET of slot ids, in one round-trip and across tenants. A screen that lists rows about
// classes of several studios — «Потребує дії» holds an item per class, and the person is not in the tenant of each — needs a
// title and nothing else, so this reads a title and does not hand the aggregate out. A slot that does not exist is simply
// absent from the result.
public interface IScheduleSlotTitleLookup
{
    Task<IReadOnlyDictionary<ScheduleSlotId, string>> GetTitlesAsync(
        IReadOnlyCollection<ScheduleSlotId> ids, CancellationToken cancellationToken);
}
