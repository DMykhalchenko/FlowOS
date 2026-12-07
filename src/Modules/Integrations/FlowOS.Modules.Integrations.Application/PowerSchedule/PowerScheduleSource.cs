// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Integrations.Application.PowerSchedule;

/// <summary>Where a person can see whose data the power-outage line shows (#12325, owner 2026-12-07). The same repository the poll reads and <c>NOTICE</c> names.</summary>
public static class PowerScheduleSource
{
    public const string Url = "https://github.com/uapowerguardkit/outage-data-ua";
}
