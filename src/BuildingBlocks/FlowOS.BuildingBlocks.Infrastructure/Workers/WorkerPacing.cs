// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Infrastructure.Workers;

/// <summary>
/// How a worker's interval is measured. The two are NOT interchangeable, and picking the wrong one for a
/// worker that talks to a rate-limited external API is a real hazard: under
/// <see cref="FixedSchedule"/> a cycle that overruns its interval is followed by the next one with no pause
/// at all.
/// </summary>
public enum WorkerPacing
{
    /// <summary>
    /// Ticks land on a fixed cadence (<c>PeriodicTimer</c>), so work duration does not push the schedule
    /// back. A tick that overruns is followed immediately by the next; at most one missed tick is queued,
    /// so a slow worker catches up without piling up. Right for a sweep that should keep up with a backlog.
    /// </summary>
    FixedSchedule = 0,

    /// <summary>
    /// The interval is an idle gap measured AFTER each tick finishes, so there is always that much quiet
    /// between two cycles however long one runs. Right for a worker whose tick calls a rate-limited API.
    /// </summary>
    AfterTick = 1,
}
