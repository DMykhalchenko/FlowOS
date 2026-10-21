// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Queries;

// The name of the class asked for, for each of a SET of hosting-request ids, in one round-trip and across tenants — «Потребує дії» holds an item per request and
// the person may act in several studios. Titles only; the aggregate is not handed out. A request that does not exist is absent from the result.
//
// CROSS-TENANT BY DESIGN, and safe only on one precondition: the ids come from rows the caller was ALREADY allowed to read (the person's own action items), exactly as
// IScheduleSlotTitleLookup. Never feed it ids from a request.
public interface ISlotHostingRequestTitleLookup
{
    Task<IReadOnlyDictionary<SlotHostingRequestId, string>> GetTitlesAsync(
        IReadOnlyCollection<SlotHostingRequestId> ids, CancellationToken cancellationToken);
}
