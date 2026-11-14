// SPDX-License-Identifier: Apache-2.0
using System.Collections.Concurrent;
using FlowOS.Modules.Integrations.Application.PowerSchedule;

namespace FlowOS.Modules.Integrations.Infrastructure.PowerSchedule;

// In memory by design: the data is public, re-read every poll, and one web process serves the platform (AGENTS.md → Production). A restart
// shows no line until the first poll, which is the honest answer for data that has not been read yet.
internal sealed class InMemoryPowerScheduleSnapshots : IPowerScheduleSnapshots
{
    private readonly ConcurrentDictionary<string, PowerRegionSchedule> _byRegion = new(StringComparer.Ordinal);

    public PowerRegionSchedule? Get(string regionId) => _byRegion.TryGetValue(regionId, out var schedule) ? schedule : null;

    public void Set(PowerRegionSchedule schedule) => _byRegion[schedule.RegionId] = schedule;
}
