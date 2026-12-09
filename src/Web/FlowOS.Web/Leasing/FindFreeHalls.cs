// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Geo;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.Rentals;
using FlowOS.Modules.Platform.Application.Places;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Leasing;

/// <summary>«Коли · на скільки · де» (D16-R4). <see cref="Origin"/> is a point or district the caller names in THIS request; it is never stored.
/// <see cref="Date"/> is read on each studio's own calendar; <see cref="NotBefore"/> on its wall clock. <see cref="OwnStudios"/> are the
/// studios the searcher runs as Host (owner ruling 2026-10-18 10:25): they dispose of their own halls directly, so they are not offered back.
/// The caller passes them from the session; a studio where the person only teaches is NOT in the list and stays visible.</summary>
public sealed record FindFreeHallsQuery(
    PlatformActorId Searcher,
    GeoCoordinates Origin,
    double RadiusKm,
    DateOnly Date,
    int DurationMinutes,
    TimeOnly? NotBefore,
    DateTimeOffset NowUtc,
    int Take = FindFreeHallsHandler.DefaultTake,
    IReadOnlyCollection<TenantId>? OwnStudios = null);

/// <summary>What a studio publishes for rent and nothing more (the hall's photo, and the space's cover when it has none) — see <c>FindFreeHallsPrivacyTests</c>, which pins this SHAPE: there is no field for
/// why an hour is busy, who holds it, or who the studio lets in free. A busy hour is simply absent from <see cref="FreeStartsUtc"/>.</summary>
public sealed record FoundHall(
    Guid LandlordTenantId,
    Guid HallId,
    string HallName,
    string SpaceName,
    string SpaceSlug,
    string? Address,
    string? HallPhotoUrl,
    string? CoverKey,
    double DistanceKm,
    long HourPriceKopecks,
    long EveningPriceKopecks,
    TimeOnly EveningFrom,
    ConfirmationMode Confirmation,
    bool FreeForSearcher,
    IReadOnlyList<string> AmenityKeys,
    IReadOnlyList<DateTimeOffset> FreeStartsUtc);

/// <summary>
/// #7361 slice 1 — free halls across studios for a teacher. Composed here because it needs Platform (studios, coordinates, amenities), Leasing
/// (what is for rent, at what price) and Scheduling (the hour-by-hour day), and none may reference another.
/// </summary>
/// <remarks>
/// Cross-tenant BY DESIGN, and the scoping rule is stated here instead of left implicit: a studio appears only if it is Active and has
/// coordinates (<c>ITenantRepository.ListActiveWithCoordinatesAsync</c>), and a hall only if Leasing offers it (<c>IsRentable</c> on terms that
/// exist, inside the plan's limit). The searcher's own position is a parameter of the call and is not kept.
/// </remarks>
public sealed class FindFreeHallsHandler
{
    public const int DefaultTake = 30;
    public const int MaxDurationMinutes = 8 * 60;
    public const double MaxRadiusKm = 100;

    private readonly ITenantRepository _tenants;
    private readonly ListOfferedHallsHandler _offered;
    private readonly IHallRepository _halls;
    private readonly GetHallOccupancyHandler _occupancy;
    private readonly GetPlaceAmenitiesHandler _amenities;
    private readonly GetOwnPractitionerProfileHandler _profile;

    public FindFreeHallsHandler(
        ITenantRepository tenants,
        ListOfferedHallsHandler offered,
        IHallRepository halls,
        GetHallOccupancyHandler occupancy,
        GetPlaceAmenitiesHandler amenities,
        GetOwnPractitionerProfileHandler profile)
    {
        _tenants = tenants;
        _offered = offered;
        _halls = halls;
        _occupancy = occupancy;
        _amenities = amenities;
        _profile = profile;
    }

    public async Task<IReadOnlyList<FoundHall>> HandleAsync(FindFreeHallsQuery query, CancellationToken cancellationToken)
    {
        if (query.DurationMinutes is < 60 or > MaxDurationMinutes || query.DurationMinutes % RentalTerms.StepMinutes != 0)
            throw new InvalidOperationException(DomainErrorCodes.HallSearch.DurationInvalid);
        if (!double.IsFinite(query.RadiusKm) || query.RadiusKm is <= 0 or > MaxRadiusKm
            || !double.IsFinite(query.Origin.Latitude) || !double.IsFinite(query.Origin.Longitude))
            throw new InvalidOperationException(DomainErrorCodes.HallSearch.RadiusInvalid);

        var today = DateOnly.FromDateTime(query.NowUtc.UtcDateTime);
        if (query.Date < today.AddDays(-1) || query.Date > today.AddDays(GetHallOccupancyHandler.MaxDays))
            throw new InvalidOperationException(DomainErrorCodes.HallSearch.DateOutOfRange);

        _ = await _profile.HandleAsync(new GetOwnPractitionerProfileQuery(query.Searcher), cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException(DomainErrorCodes.HallSearch.PractitionerRequired);

        var own = query.OwnStudios ?? [];
        var studios = (await _tenants.ListActiveWithCoordinatesAsync(cancellationToken).ConfigureAwait(false))
            .Where(t => !own.Contains(t.Id))
            .Select(t => (Tenant: t, DistanceKm: query.Origin.DistanceKm(t.Coordinates!.Value)))
            .Where(x => x.DistanceKm <= query.RadiusKm)
            .OrderBy(x => x.DistanceKm)
            .ToList();

        var take = Math.Clamp(query.Take, 1, 100);
        var found = new List<FoundHall>();
        foreach (var (tenant, distanceKm) in studios)
        {
            var offered = await _offered.HandleAsync(new ListOfferedHallsQuery(tenant.Id, query.Searcher), cancellationToken).ConfigureAwait(false);
            if (offered.Count == 0)
                continue;

            var halls = (await _halls.GetByTenantAsync(tenant.Id, cancellationToken).ConfigureAwait(false)).ToDictionary(h => h.Id.Value);
            // One studio with a zone this host cannot resolve must not take the search down for every other studio.
            if (!TimeZoneInfo.TryFindSystemTimeZoneById(tenant.TimeZoneId, out var zone))
                continue;

            PlaceAmenitiesDto? amenities = null;

            foreach (var hall in offered)
            {
                if (!halls.TryGetValue(hall.HallId, out var entity))
                    continue;

                var days = await _occupancy
                    .HandleAsync(
                        new GetHallOccupancyQuery(
                            tenant.Id, new HallId(hall.HallId), query.Date, 1, tenant.TimeZoneId, query.NowUtc, OfferedHoursOf(hall.Hours)),
                        cancellationToken)
                    .ConfigureAwait(false);
                var starts = FreeStarts(days[0].Hours, query.DurationMinutes, query.NotBefore, zone);
                if (starts.Count == 0)
                    continue;

                amenities ??= await _amenities.HandleAsync(new GetPlaceAmenitiesQuery(tenant.Id), cancellationToken).ConfigureAwait(false);
                found.Add(new FoundHall(
                    tenant.Id.Value, hall.HallId, entity.Name, tenant.Name, tenant.Slug,
                    FlowOS.Web.Geo.SpaceAddress.Line(tenant.StreetAddress, tenant.AddressLocality, tenant.AddressNote), entity.PhotoUrl, tenant.Gallery.Select(g => g.Key).FirstOrDefault(), distanceKm,
                    hall.HourPriceKopecks, hall.EveningPriceKopecks, hall.EveningFrom, hall.Confirmation, hall.FreeForSearcher,
                    [.. amenities.Amenities.Select(a => a.Key)], starts));
            }
        }

        return [.. found.OrderBy(h => h.DistanceKm).ThenBy(h => h.HourPriceKopecks).ThenBy(h => h.HallId).Take(take)];
    }

    // «Забронювати» from a match row (D52-X63x (4), #12375): the ONE hall the teacher was told about, on the day and for the length of the request, with no search area. The same read as
    // the search (the hall must be offered to this teacher and have a free run), so a hall that is no longer free answers empty and the page says so instead of opening a dead sheet.
    public async Task<FoundHall?> HandleForHallAsync(
        PlatformActorId searcher, Guid hallId, DateOnly date, int durationMinutes, TimeOnly? notBefore, DateTimeOffset nowUtc,
        IReadOnlyCollection<TenantId> ownStudios, CancellationToken cancellationToken)
    {
        if (durationMinutes is < 60 or > MaxDurationMinutes || durationMinutes % RentalTerms.StepMinutes != 0)
            throw new InvalidOperationException(DomainErrorCodes.HallSearch.DurationInvalid);

        foreach (var tenant in await _tenants.ListActiveWithCoordinatesAsync(cancellationToken).ConfigureAwait(false))
        {
            if (ownStudios.Contains(tenant.Id) || !TimeZoneInfo.TryFindSystemTimeZoneById(tenant.TimeZoneId, out var zone))
                continue;

            var offered = await _offered.HandleAsync(new ListOfferedHallsQuery(tenant.Id, searcher), cancellationToken).ConfigureAwait(false);
            if (offered.FirstOrDefault(h => h.HallId == hallId) is not { } hall)
                continue;

            var entity = (await _halls.GetByTenantAsync(tenant.Id, cancellationToken).ConfigureAwait(false)).FirstOrDefault(h => h.Id.Value == hallId);
            if (entity is null)
                return null;

            var days = await _occupancy
                .HandleAsync(
                    new GetHallOccupancyQuery(tenant.Id, new HallId(hall.HallId), date, 1, tenant.TimeZoneId, nowUtc, OfferedHoursOf(hall.Hours)),
                    cancellationToken)
                .ConfigureAwait(false);
            var starts = FreeStarts(days[0].Hours, durationMinutes, notBefore, zone);
            if (starts.Count == 0)
                return null;

            var amenities = await _amenities.HandleAsync(new GetPlaceAmenitiesQuery(tenant.Id), cancellationToken).ConfigureAwait(false);
            return new FoundHall(
                tenant.Id.Value, hall.HallId, entity.Name, tenant.Name, tenant.Slug,
                FlowOS.Web.Geo.SpaceAddress.Line(tenant.StreetAddress, tenant.AddressLocality, tenant.AddressNote), entity.PhotoUrl, tenant.Gallery.Select(g => g.Key).FirstOrDefault(), 0,
                hall.HourPriceKopecks, hall.EveningPriceKopecks, hall.EveningFrom, hall.Confirmation, hall.FreeForSearcher,
                [.. amenities.Amenities.Select(a => a.Key)], starts);
        }

        return null;
    }

    // The starts of every run of consecutive FREE hours that covers `durationMinutes`, from the earliest wall-clock time the teacher gave. The day is read hour by hour,
    // so a window that ends in the middle of an hour needs that whole hour free (1,5 h from 18:00 needs 18:00 and 19:00): a half-hour that is really free but sits in a busy
    // hour is not offered, never the other way round — the request itself is checked on its exact window. An hour that is busy for any reason, or not offered, breaks
    // the run — and the reason never travels (Free is the only kind that counts).
    public static IReadOnlyList<DateTimeOffset> FreeStarts(
        IReadOnlyList<HallHour> hours, int durationMinutes, TimeOnly? notBefore, TimeZoneInfo zone)
    {
        var cells = (durationMinutes + 59) / 60;
        var starts = new List<DateTimeOffset>();
        for (var i = 0; i + cells <= hours.Count; i++)
        {
            if (!hours.Skip(i).Take(cells).All(h => h.Kind == HallHourKind.Free))
                continue;

            var local = TimeOnly.FromDateTime(TimeZoneInfo.ConvertTime(hours[i].StartUtc, zone).DateTime);
            if (notBefore is { } floor && local < floor)
                continue;

            starts.Add(hours[i].StartUtc);
        }

        return starts;
    }

    private static Dictionary<DayOfWeek, OfferedSpan>? OfferedHoursOf(RentalHours hours)
        => Enum.GetValues<DayOfWeek>()
            .Select(d => (Day: d, Span: hours.SpanOf(d)))
            .Where(x => x.Span is not null)
            .ToDictionary(x => x.Day, x => new OfferedSpan(x.Span!.Value.FromMinutes, x.Span.Value.ToMinutes));

}
