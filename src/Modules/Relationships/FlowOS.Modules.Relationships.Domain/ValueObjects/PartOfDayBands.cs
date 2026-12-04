// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Relationships.Domain.ValueObjects;

// The hours of «ранок / день / вечір» (owner 04.12, #12147): read from a class's START time in the space's local time;
// a boundary belongs to the later part, so 12:00 is «день» and 17:00 is «вечір». One rule for requests, «Попит» and matching —
// not the hall's «Вечір з», which stays the evening rate of a hall (D52-X42).
public static class PartOfDayBands
{
    public static readonly TimeOnly DayStarts = new(12, 0);
    public static readonly TimeOnly EveningStarts = new(17, 0);

    public static PartsOfDay Of(TimeOnly start) =>
        start < DayStarts ? PartsOfDay.Morning
        : start < EveningStarts ? PartsOfDay.Day
        : PartsOfDay.Evening;
}
