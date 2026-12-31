// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Scheduling;

/// <summary>One bookable class in the shape of a row of <c>/p</c> or <c>/s</c>. <see cref="FreePlaces"/> is capacity less confirmed bookings, never below 0;
/// 0 means the row offers the waitlist («У чергу»).</summary>
public sealed record CatalogClass(
    Guid SlotId,
    string? TenantSlug,
    string? StudioName,
    string Title,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    string? InstructorName,
    int Capacity,
    int FreePlaces,
    long? PriceKopecks,
    bool IsOnline,
    bool IsToday,
    // #13437 — the hall of the class, read only when the request asks for hall names.
    string? HallName = null)
{
    // The same door the rows of /p and /s use: a studio-less class books through the slug-less route.
    public string BookingHref => TenantSlug is null ? $"/events/{SlotId}/book" : $"/s/{TenantSlug}/book/{SlotId}";
}

/// <summary>A run of free hours of one hall today, as the hall's studio offers them for rent. The tariff is the studio's published one
/// («денний тариф» / evening from <see cref="IsEvening"/>); who holds the other hours, and why, never travels.</summary>
public sealed record CatalogFreeWindow(
    Guid HallId,
    string HallName,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    long HourPriceKopecks,
    bool IsEvening);

/// <summary>The hourly-rental accent of a space (D19-S7): how many halls it lets and for how many people, from what hour price, and what is free today.</summary>
public sealed record CatalogRental(
    int HallCount,
    int MaxPeople,
    long FromHourPriceKopecks,
    int FreeHoursToday,
    IReadOnlyList<CatalogFreeWindow> Windows);

/// <summary>The actors (teachers) and spaces (tenants) of one catalog page. <see cref="NowUtc"/> is a parameter so the answer is reproducible.</summary>
public sealed record CatalogScheduleRequest(
    IReadOnlyCollection<Guid> ActorIds,
    IReadOnlyCollection<Guid> TenantIds,
    DateTimeOffset NowUtc,
    bool WithHallNames = false);

public sealed record CatalogSubjectSchedule(
    IReadOnlyList<CatalogClass> Nearest,
    bool HasOnline,
    bool HasPlacesToday,
    CatalogRental? Rental)
{
    /// <summary>How many of the nearest classes a card holds.</summary>
    public const int NearestLimit = 2;

    /// <summary>How many of the subject's classes are still ahead before the week ends; 0 when the caller gave no week end.</summary>
    public int ThisWeek { get; init; }

    public static CatalogSubjectSchedule Empty { get; } = new([], false, false, null);
}

/// <summary>Keyed by the id the caller asked with; a subject with nothing to show is present with <see cref="CatalogSubjectSchedule.Empty"/>.</summary>
public sealed record CatalogSchedule(
    IReadOnlyDictionary<Guid, CatalogSubjectSchedule> ByActor,
    IReadOnlyDictionary<Guid, CatalogSubjectSchedule> ByTenant);
