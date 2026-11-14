// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Integrations.Application.PowerSchedule;

/// <summary>The last good schedule of each region, held by the platform and not by any studio. A failed poll leaves the held snapshot as it was; it is the reader's freshness rule, not the poll, that decides it is too old.</summary>
public interface IPowerScheduleSnapshots
{
    PowerRegionSchedule? Get(string regionId);

    void Set(PowerRegionSchedule schedule);
}
