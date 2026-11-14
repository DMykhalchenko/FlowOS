// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;

namespace FlowOS.Modules.Scheduling.Application.Queries;

// #10378 — the classes an alarm may hold, across the given spaces: what the alarm consumer reads each minute (a separate contract, like IAlarmedSlotReader, so the ~20
// implementers of IScheduleSlotRepository are not touched for one system read).
public interface IAlarmWindowSlotReader
{
    /// <summary>
    /// The classes of these spaces that are open for booking or paused (the only states an alarm can hold), not online (an online class has no place to take shelter from),
    /// and that are RUNNING at <paramref name="from"/> or START before <paramref name="to"/> — interval overlap of [from, to), never «starts inside it», because a class that
    /// began before the window and has not ended is the first one an alarm concerns.
    /// </summary>
    Task<IReadOnlyList<ScheduleSlot>> GetHoldableInWindowAsync(IReadOnlyCollection<TenantId> tenantIds, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);
}
