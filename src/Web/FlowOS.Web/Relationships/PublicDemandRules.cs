// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Web.Relationships;

/// <summary>A published class with a free place in the next fortnight, as the public «Попит» compares it with a group. <see cref="City"/> is null online.</summary>
internal sealed record DemandClass(string? Discipline, SessionFormat Format, string? City, DayOfWeek Day, PartsOfDay Part);

/// <summary>The public «Попит»'s own rules (#12147 layer 14, the owner's rulings of 05.12).</summary>
internal static class PublicDemandRules
{
    /// <summary>The address segment of the online groups (online is a format, not a city).</summary>
    public const string OnlineSegment = "онлайн";

    public static string SegmentOf(City city) => city.NameUk.ToLowerInvariant();

    /// <summary>The city slug a group belongs to on the page: online groups have no city of their own.</summary>
    public static string PlaceOf(PublicDemandGroup group) => group.City ?? ICityReference.OnlineSlug;

    /// <summary>The city slug of an address segment (<see cref="ICityReference.OnlineSlug"/> for «онлайн»), or null: no such page.</summary>
    public static string? PlaceOfSegment(string segment, ICityReference cities) =>
        string.Equals(segment, OnlineSegment, StringComparison.OrdinalIgnoreCase) ? ICityReference.OnlineSlug
        : cities.All.FirstOrDefault(c => string.Equals(SegmentOf(c), segment, StringComparison.OrdinalIgnoreCase))?.Slug;

    public static SessionFormat FormatOf(string classFormat, string eventType) =>
        classFormat == "Online" ? SessionFormat.Online : eventType == "Individual" ? SessionFormat.Individual : SessionFormat.Group;

    /// <summary>A group is not shown while somebody near already holds such a class: same discipline, format and city, on one of its days, in its part of the day.</summary>
    public static bool IsServed(PublicDemandGroup group, IEnumerable<DemandClass> classes) => classes.Any(c =>
        string.Equals(c.Discipline, group.Discipline, StringComparison.OrdinalIgnoreCase)
        && c.Format == group.Format
        && string.Equals(c.City, group.City, StringComparison.Ordinal)
        && group.Days.HasFlag(DayBit(c.Day))
        && c.Part == group.Part);

    public static SeekDays DayBit(DayOfWeek day) => (SeekDays)(1 << (((int)day + 6) % 7));
}
