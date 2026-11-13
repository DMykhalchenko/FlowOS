// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Gamification.Application.Rewards;

/// <summary>
/// The clock the weeks of a streak are drawn on (#7335, DEC-403: Monday to Sunday in the studio's zone). Implemented in Web by the studio
/// clock, the same seam Scheduling's weekly quota uses; Gamification does not know where the zone comes from.
/// </summary>
public interface IStreakTimeZone
{
    TimeZoneInfo Zone { get; }
}
