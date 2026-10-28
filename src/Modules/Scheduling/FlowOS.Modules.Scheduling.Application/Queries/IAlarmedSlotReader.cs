// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Scheduling.Domain.Entities;

namespace FlowOS.Modules.Scheduling.Application.Queries;

// #7347 — every class that is in an alarm right now, across tenants: what the alarm sweep reads to find the ones that outlasted their space's threshold. A separate
// contract so the ~20 implementers of IScheduleSlotRepository are not touched for one system read.
public interface IAlarmedSlotReader
{
    Task<IReadOnlyList<ScheduleSlot>> GetInAlarmAsync(CancellationToken cancellationToken);
}
