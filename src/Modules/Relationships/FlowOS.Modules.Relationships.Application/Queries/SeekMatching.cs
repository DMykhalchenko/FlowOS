// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Application.Queries;

/// <summary>
/// A newly published class or series as a «Шукаю» request is compared with it (#12147 layer 15). <see cref="City"/> is null online;
/// <see cref="Day"/> and <see cref="Part"/> are read from the start time in the space's local time (<see cref="PartOfDayBands"/>).
/// </summary>
public sealed record OfferedClass(
    Guid? Teacher, Guid? Space, string? Discipline, SessionFormat Format, string? City, DayOfWeek Day, PartsOfDay Part);

/// <summary>Whether a class answers a request (D52-X63q, owner 05.12). Places, the 14 days and confidential classes are the candidate list's question.</summary>
public static class SeekMatching
{
    public static bool Matches(SessionInterestRequest request, OfferedClass offered)
    {
        // A dated request of the old sheet names one moment, not «Коли»: its teacher answers it.
        if (request.Status != RequestStatus.Open || request.Window is not null)
            return false;

        // To a teacher: only their classes. From a space's link: only that space's. To everyone: any.
        if (request.PractitionerId is { } teacher && offered.Teacher != teacher.Value)
            return false;
        if (request.StudioHintId is { } space && offered.Space != space)
            return false;

        if (request.Discipline is { } discipline && !string.Equals(discipline, offered.Discipline, StringComparison.OrdinalIgnoreCase))
            return false;
        if (request.Format != offered.Format)
            return false;

        // The district is not compared, it is only shown. Online has no city, and a request that named none accepts any.
        if (offered.Format != SessionFormat.Online && request.PlaceCitySlug is { } city && !string.Equals(city, offered.City, StringComparison.Ordinal))
            return false;

        var wanted = request.WhenTime is { } time ? PartOfDayBands.Of(time) : request.WhenParts;
        return request.WhenDays.HasFlag(DayBit(offered.Day)) && (wanted & offered.Part) != 0;
    }

    private static SeekDays DayBit(DayOfWeek day) => SeekWhen.DayOf(day);
}
