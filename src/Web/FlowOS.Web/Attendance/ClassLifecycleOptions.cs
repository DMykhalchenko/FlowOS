// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Attendance;

// #3142 — the switch and horizons for clock-driven class opening. Bound from the "ClassLifecycle"
// config section (TimeSpans as "hh:mm:ss"). AutoOpenEnabled defaults to FALSE: turning classes into
// facts by the clock is a behaviour change, so it ships off and is enabled deliberately per environment,
// without reverting the closing form or the presence model (epic #3083).
public sealed class ClassLifecycleOptions
{
    public const string SectionName = "ClassLifecycle";

    // The master switch. OFF → the service sweeps nothing.
    public bool AutoOpenEnabled { get; set; }

    // How far back a just-passed start is still eligible for auto-open. Bounds retroactivity so enabling
    // the switch never back-opens ancient classes (owner ruling: the grace-window family, ~24-48h).
    public TimeSpan LookbackWindow { get; set; } = TimeSpan.FromHours(24);

    // How often the service sweeps for newly-started classes.
    public TimeSpan PollInterval { get; set; } = TimeSpan.FromMinutes(5);
}
