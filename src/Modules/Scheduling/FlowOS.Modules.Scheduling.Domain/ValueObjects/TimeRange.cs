// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Scheduling.Domain.ValueObjects;

public readonly record struct TimeRange(DateTimeOffset StartUtc, DateTimeOffset EndUtc)
{
    public bool IsValid() => EndUtc > StartUtc;

    // #4480 — centralizes the interval-intersection formula so PractitionerAvailability.Overlaps and any
    // future caller share one definition of "overlap" (strict: an abutting pair, one's End == the other's
    // Start, does NOT overlap) rather than each re-deriving it.
    public bool Overlaps(TimeRange other) => StartUtc < other.EndUtc && other.StartUtc < EndUtc;
}
