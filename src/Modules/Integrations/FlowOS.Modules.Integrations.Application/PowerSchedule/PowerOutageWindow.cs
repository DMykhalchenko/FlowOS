// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Integrations.Application.PowerSchedule;

/// <summary>A planned outage inside one day, in minutes from the local midnight: <c>EndMinute</c> may be 1440 (the end of the day), which a <see cref="TimeOnly"/> cannot hold.</summary>
public readonly record struct PowerOutageWindow(int StartMinute, int EndMinute)
{
    public override string ToString() => $"{Format(StartMinute)}–{Format(EndMinute)}";

    private static string Format(int minute) => $"{minute / 60:00}:{minute % 60:00}";
}
