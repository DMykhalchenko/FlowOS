// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Scheduling.Domain.ValueObjects;

// D52-B1 / #10300 — «Скасувати, якщо мало записів»: the class is cancelled by the system when fewer than MinBookings people have booked
// by HoursBefore hours before its start. Lives on the class (its owner's choice); a series passes it to every repeat and each repeat is
// checked on its own. «No booking at all» is MinBookings = 1. The rule is a fact about the class, not about the bookings: Scheduling holds
// no booking state, so the sweep that applies it reads the count from Booking in the Web composition.
public readonly record struct MinBookingsRule(int MinBookings, int HoursBefore)
{
    // The hours the owner ratified (2026-11-10): the picker offers exactly these, and 3 is what a new class starts with.
    public static readonly IReadOnlyList<int> AllowedHours = [1, 2, 3, 6, 12, 24];

    public const int DefaultHoursBefore = 3;

    public static MinBookingsRule Create(int minBookings, int hoursBefore, int? capacity)
    {
        var rule = new MinBookingsRule(minBookings, hoursBefore);
        rule.EnsureValid(capacity);
        return rule;
    }

    // `capacity` is null only for a draft that has none yet; the upper bound is then checked when the class is given one.
    public void EnsureValid(int? capacity)
    {
        if (MinBookings < 1)
            throw new InvalidOperationException("schedule.min_bookings_invalid");

        if (capacity is { } seats && MinBookings > seats)
            throw new InvalidOperationException("schedule.min_bookings_exceeds_capacity");

        if (!AllowedHours.Contains(HoursBefore))
            throw new InvalidOperationException("schedule.min_bookings_hours_invalid");
    }

    // The instant the check is made for a class starting at `startUtc`.
    public DateTimeOffset CheckAtUtc(DateTimeOffset startUtc) => startUtc - TimeSpan.FromHours(HoursBefore);
}
