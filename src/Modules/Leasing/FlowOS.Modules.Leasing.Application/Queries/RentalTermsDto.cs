// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Leasing.Domain.Rentals;

namespace FlowOS.Modules.Leasing.Application.Queries;

// One weekday's span of «Години для оренди» in whole minutes of the hall's local day; a day with no span is closed and is simply absent.
public sealed record RentalDaySpanDto(DayOfWeek Day, int FromMinutes, int ToMinutes);

// The terms as a form needs them: prices in kopecks, the evening as a window «Від – До» (D28-E1), the weekend option, the hours by day. `HallId` is null
// for the studio's default row; `IsOwnRow` says which row ANSWERED — a hall with no row of its own reads the studio's default, and a form must be able
// to tell the two apart (saving under the hall's id creates the hall's own row).
public sealed record RentalTermsDto(
    Guid? HallId,
    bool IsOwnRow,
    long HourPriceKopecks,
    long EveningPriceKopecks,
    TimeOnly EveningFrom,
    int EveningToMinutes,
    bool WeekendAllDayEvening,
    string Confirmation,
    int FreeCancelHours,
    IReadOnlyList<Guid> FreeForActorIds,
    IReadOnlyList<RentalDaySpanDto> Hours,
    bool IsRentable,
    int MinimumMinutes = RentalTerms.StepMinutes,
    bool OwnScheduleWins = true)
{
    public static RentalTermsDto From(RentalTerms terms, Guid? askedHallId)
    {
        var spans = new List<RentalDaySpanDto>(7);
        foreach (var day in Enum.GetValues<DayOfWeek>())
        {
            if (terms.Hours.SpanOf(day) is { } span)
                spans.Add(new RentalDaySpanDto(day, span.FromMinutes, span.ToMinutes));
        }

        return new RentalTermsDto(
            terms.HallId, terms.HallId == askedHallId, terms.HourPriceKopecks, terms.EveningPriceKopecks, terms.EveningFrom,
            terms.EveningToMinutes, terms.WeekendAllDayEvening, terms.Confirmation.ToString(), terms.FreeCancelHours,
            terms.FreeForActorIds, spans, terms.IsRentable, terms.MinimumMinutes, terms.OwnScheduleWins);
    }
}
