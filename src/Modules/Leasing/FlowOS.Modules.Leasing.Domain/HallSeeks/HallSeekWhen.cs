// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Leasing.Domain.HallSeeks;

// «Коли» of a hall request (D52-X63b): days of the week and EITHER parts of the day OR one start time — a wish for a regular slot, not a
// date. Mirrors Relationships' SeekWhen; Validate is what the aggregate holds every value to.
public readonly record struct HallSeekWhen(HallSeekDays Days, HallSeekPartsOfDay Parts, TimeOnly? Time)
{
    private const HallSeekDays AllDays = HallSeekDays.Monday | HallSeekDays.Tuesday | HallSeekDays.Wednesday | HallSeekDays.Thursday
        | HallSeekDays.Friday | HallSeekDays.Saturday | HallSeekDays.Sunday;

    private const HallSeekPartsOfDay AllParts = HallSeekPartsOfDay.Morning | HallSeekPartsOfDay.Day | HallSeekPartsOfDay.Evening;

    public void Validate()
    {
        if (Days == HallSeekDays.None || (Days & ~AllDays) != 0)
            throw new InvalidOperationException("hall_seek.when_required");
        if ((Parts & ~AllParts) != 0 || (Parts == HallSeekPartsOfDay.None) == (Time is null))
            throw new InvalidOperationException("hall_seek.when_ambiguous");
    }
}
