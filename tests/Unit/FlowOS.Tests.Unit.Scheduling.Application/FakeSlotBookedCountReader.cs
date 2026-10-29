// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Tests.Unit.Scheduling.Application;

// #9039 — a slot with no entry has nobody booked; Asked counts the reads, so a test can say "not asked" rather than infer it.
internal sealed class FakeSlotBookedCountReader : ISlotBookedCountReader
{
    private readonly Dictionary<ScheduleSlotId, int> _counts = [];

    public int Asked { get; private set; }

    public FakeSlotBookedCountReader Booked(ScheduleSlotId slotId, int count)
    {
        _counts[slotId] = count;
        return this;
    }

    public Task<int> CountAsync(ScheduleSlotId slotId, CancellationToken cancellationToken)
    {
        Asked++;
        return Task.FromResult(_counts.GetValueOrDefault(slotId));
    }
}
