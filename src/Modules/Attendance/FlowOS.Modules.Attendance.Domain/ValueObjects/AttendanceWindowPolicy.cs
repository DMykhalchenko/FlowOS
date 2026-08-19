// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Attendance.Domain.ValueObjects;

// Attendance recording policy — defines when a no-show may be written and how many
// repeated no-shows are considered notable. Recording is always a fact, never a
// penalty or automatic sanction (DEC-027). §Open S-05, issue #1315.
public readonly record struct AttendanceWindowPolicy
{
    // 15 min after session start is long enough to distinguish a late arrival
    // from a genuine no-show, and short enough to allow same-day reconciliation.
    // Threshold of 3 matches the domain scenario §Open S-05 "three strikes" visibility.
    public static readonly AttendanceWindowPolicy Default = new(
        noShowWindowDuration: TimeSpan.FromMinutes(15),
        repeatedNoShowThreshold: 3);

    public TimeSpan NoShowWindowDuration { get; init; }
    public int RepeatedNoShowThreshold { get; init; }

    public AttendanceWindowPolicy(TimeSpan noShowWindowDuration, int repeatedNoShowThreshold)
    {
        if (noShowWindowDuration < TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(noShowWindowDuration), "Window must be non-negative.");
        if (repeatedNoShowThreshold < 1)
            throw new ArgumentOutOfRangeException(nameof(repeatedNoShowThreshold), "Threshold must be at least 1.");

        NoShowWindowDuration = noShowWindowDuration;
        RepeatedNoShowThreshold = repeatedNoShowThreshold;
    }

    // True once enough time has elapsed after session start that a no-show is unambiguous.
    public bool IsNoShowRecordingAllowed(DateTimeOffset scheduledStartAt, DateTimeOffset now)
        => now >= scheduledStartAt + NoShowWindowDuration;
}
