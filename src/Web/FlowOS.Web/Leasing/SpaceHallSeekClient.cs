// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.HallSeeks;
using FlowOS.Modules.Leasing.Domain.Rentals;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Practitioner.Application.Hiding;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Relationships;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Leasing;

// «Шукають зал» at the host (D52-X63b, #12320 layer 3): the open requests of teachers that fit this space's halls for rent — the same city, a hall with
// room for the people, and a price the teacher's ceiling reaches — each with the teacher's name and the link of their public profile.
public sealed record SpaceHallSeekRow(
    Guid RequestId,
    string TeacherName,
    string ProfileSlug,
    HallSeekWhen When,
    HallSeekDuration Duration,
    HallSeekArrangement Arrangement,
    long? MaxHourPriceKopecks,
    int People,
    IReadOnlyList<string> Needs,
    string? Discipline,
    IReadOnlyList<SpaceHallSeekHall> Halls,
    DateOnly FirstDate,
    bool Declined = false,
    bool LeadsHere = false);

// A request this space offered a hall to and the teacher fulfilled elsewhere: the name short, the offer's days and time (D52-X63t, board HallsSeekClosed).
public sealed record SpaceHallSeekClosed(string TeacherName, HallSeekDays Days, TimeOnly Start);

// One hall of the space the request fits, with what its rent would be at each start the host may offer (the dearest of the asked days, per occurrence).
// A start whose price passes the teacher's ceiling is the only one quoted; FlatKopecks is the same window at the hall's plain hour price, so a dearer quote reads as a tariff.
public sealed record SpaceHallSeekHall(Guid HallId, string Name, int Capacity, bool Offered, IReadOnlyDictionary<TimeOnly, long> QuotedKopecks, long FlatKopecks = 0);

// What the host chose in «Запропонувати зал»: a hall, the start (one of the row's options), once or every week, and the last day of a weekly series.
public sealed record SpaceHallSeekOfferChoice(Guid RequestId, Guid HallId, TimeOnly Start, bool Weekly, DateOnly? Until);

public interface ISpaceHallSeekClient
{
    // The tenant is the signed-in host's, passed by the caller from the session. A space that has no city the catalogue knows, or no hall for rent, sees none.
    Task<IReadOnlyList<SpaceHallSeekRow>> ListAsync(TenantId tenant, CancellationToken cancellationToken);

    Task<IReadOnlyList<SpaceHallSeekClosed>> ListClosedAsync(TenantId tenant, CancellationToken cancellationToken);

    // «Запропонувати зал»: refusals come as the domain's own error codes (InvalidOperationException).
    Task OfferAsync(TenantId tenant, SpaceHallSeekOfferChoice choice, CancellationToken cancellationToken);
}

// One DI scope per call (ADR-0014).
public sealed class SpaceHallSeekClient : ISpaceHallSeekClient
{
    private readonly IServiceScopeFactory _scopes;

    public SpaceHallSeekClient(IServiceScopeFactory scopes) => _scopes = scopes;

    public async Task<IReadOnlyList<SpaceHallSeekRow>> ListAsync(TenantId tenant, CancellationToken cancellationToken)
    {
        await using var scope = _scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;

        if (await ResolveSpaceAsync(services, tenant, cancellationToken).ConfigureAwait(false) is not { } space || space.Halls.Count == 0)
            return [];

        // The city's newest MaxRows requests are read first and the size, price and profile filters apply to them: in a very busy city an older
        // request that fits can fall off the list until the newer ones expire (accepted for now; the fit would have to move into the query).
        var requests = await services.GetRequiredService<ListOpenHallSeekRequestsInCitiesHandler>()
            .HandleAsync(new ListOpenHallSeekRequestsInCitiesQuery([space.CitySlug]), cancellationToken).ConfigureAwait(false);

        var offers = await services.GetRequiredService<ListHallSeekOffersForHostHandler>()
            .HandleAsync(new ListHallSeekOffersForHostQuery(tenant, requests.Select(r => r.Id).ToList()), cancellationToken).ConfigureAwait(false);

        // A teacher's «Не підходить» ends only that offer: the request stays here with its key, and a quiet line says it was declined (D52-X63t).
        var declined = await services.GetRequiredService<ListDeclinedHallSeekRequestsForHostHandler>()
            .HandleAsync(new ListHallSeekOffersForHostQuery(tenant, requests.Select(r => r.Id).ToList()), cancellationToken).ConfigureAwait(false);

        var profiles = services.GetRequiredService<IPractitionerProfileRepository>();
        var hidden = await services.GetRequiredService<IPractitionerHiddenActors>().GetAsync(HidingLevels.Everywhere, cancellationToken).ConfigureAwait(false);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(services.GetRequiredService<TimeProvider>().GetUtcNow(), space.Zone).Date);
        var collaborations = services.GetRequiredService<IStudioCollaborationRepository>();
        var rows = new List<SpaceHallSeekRow>();
        foreach (var request in requests)
        {
            var fitting = FittingHalls(request, space.Halls, space.Zone);
            if (fitting.Count == 0 || hidden.Hides(request.TeacherActorId))
                continue;

            // A teacher with no public profile cannot be linked to, and the board shows the name as the way to it: such a request is not shown.
            var profile = await profiles.FindByActorAsync(request.TeacherActorId, cancellationToken).ConfigureAwait(false);
            if (profile is not { IsLinkable: true } || string.IsNullOrWhiteSpace(profile.DisplayName))
                continue;

            var starts = StartOptions(request.When);
            var offered = offers.Where(o => o.RequestId == request.Id).Select(o => o.HallId).ToHashSet();
            var offerHalls = fitting
                .Select(h => new SpaceHallSeekHall(
                    h.HallId, h.Name, h.Capacity, offered.Contains(h.HallId),
                    starts.Where(start => WithinCeilingAt(h.Terms, request, start, space.Zone))
                        .ToDictionary(start => start, start => DearestPrice(h.Terms, request.When, start, (int)request.Duration, space.Zone)),
                    h.Terms.HourPriceKopecks * (int)request.Duration / 60))
                .ToList();

            rows.Add(new SpaceHallSeekRow(
                request.Id, profile.DisplayName.Trim(), profile.Slug.Value, request.When, request.Duration, request.Arrangement,
                request.MaxHourPriceKopecks, request.People, request.Needs, request.Discipline, offerHalls,
                FirstDateOf(request.When.Days, today), declined.Contains(request.Id),
                await collaborations.HasActiveAsync(tenant, request.TeacherActorId, cancellationToken).ConfigureAwait(false)));
        }

        return rows;
    }

    public async Task<IReadOnlyList<SpaceHallSeekClosed>> ListClosedAsync(TenantId tenant, CancellationToken cancellationToken)
    {
        await using var scope = _scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var closed = await services.GetRequiredService<ListHallSeeksClosedElsewhereHandler>()
            .HandleAsync(new ListHallSeeksClosedElsewhereQuery(tenant), cancellationToken).ConfigureAwait(false);
        if (closed.Count == 0)
            return [];

        var profiles = services.GetRequiredService<IPractitionerProfileRepository>();
        var hidden = await services.GetRequiredService<IPractitionerHiddenActors>().GetAsync(HidingLevels.Everywhere, cancellationToken).ConfigureAwait(false);
        var lines = new List<SpaceHallSeekClosed>();
        foreach (var item in closed.Where(c => !hidden.Hides(c.Teacher)))
        {
            var profile = await profiles.FindByActorAsync(item.Teacher, cancellationToken).ConfigureAwait(false);
            if (profile is { IsLinkable: true } && MySeekRequestRows.ShortName(profile.DisplayName) is { } name)
                lines.Add(new SpaceHallSeekClosed(name, item.Days, item.StartTime));
        }

        return lines;
    }

    public async Task OfferAsync(TenantId tenant, SpaceHallSeekOfferChoice choice, CancellationToken cancellationToken)
    {
        await using var scope = _scopes.CreateAsyncScope();
        var services = scope.ServiceProvider;

        var space = await ResolveSpaceAsync(services, tenant, cancellationToken).ConfigureAwait(false);
        var request = await services.GetRequiredService<IHallSeekRepository>()
            .FindByIdAsync(HallSeekRequestId.From(choice.RequestId), cancellationToken).ConfigureAwait(false);
        if (space is null || request is null)
            throw new InvalidOperationException(DomainErrorCodes.HallSeek.NotOpen);

        // The same fit the list shows: the sheet offers only such halls, and a call that names another is refused here, not trusted.
        var dto = new HallSeekRequestForHostDto(
            request.Id.Value, request.TeacherActorId, request.When, request.Place, request.Duration, request.Arrangement, request.MaxHourPriceKopecks,
            request.People, request.Needs, request.Discipline);
        var hall = FittingHalls(dto, space.Halls, space.Zone).FirstOrDefault(h => h.HallId == choice.HallId);
        if (hall is null || !StartOptions(request.When).Contains(choice.Start) || !WithinCeilingAt(hall.Terms, dto, choice.Start, space.Zone))
            throw new InvalidOperationException(DomainErrorCodes.HallSeekOffer.HallDoesNotFit);

        // A sheet left open can outlive the teacher's profile: the list does not show such a request, and it is not offered to here either.
        var hidden = await services.GetRequiredService<IPractitionerHiddenActors>().GetAsync(HidingLevels.Everywhere, cancellationToken).ConfigureAwait(false);
        var profile = await services.GetRequiredService<IPractitionerProfileRepository>().FindByActorAsync(request.TeacherActorId, cancellationToken).ConfigureAwait(false);
        if (hidden.Hides(request.TeacherActorId) || profile is not { IsLinkable: true })
            throw new InvalidOperationException(DomainErrorCodes.HallSeek.NotOpen);

        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(services.GetRequiredService<TimeProvider>().GetUtcNow(), space.Zone).Date);
        var first = FirstDateOf(request.WhenDays, today);
        var until = choice.Weekly && choice.Until is { } last ? last : first;

        await services.GetRequiredService<OfferHallToSeekRequestHandler>().HandleAsync(
            new OfferHallToSeekRequestCommand(tenant, space.CitySlug, choice.RequestId, choice.HallId, request.WhenDays, choice.Start, first, until, space.ZoneId),
            cancellationToken).ConfigureAwait(false);
    }

    // The host's space as the offer reads it: the catalogue city of its address, its zone, and its halls for rent with the terms that price them.
    internal sealed record Space(string CitySlug, string ZoneId, TimeZoneInfo Zone, IReadOnlyList<SeekHall> Halls);

    internal static async Task<Space?> ResolveSpaceAsync(IServiceProvider services, TenantId tenant, CancellationToken cancellationToken)
    {
        var studio = await services.GetRequiredService<ITenantRepository>().FindAsync(tenant, cancellationToken).ConfigureAwait(false);
        if (studio is null || !services.GetRequiredService<ICityReference>().TryResolveLocality(studio.AddressLocality, out var city))
            return null;

        if (!TimeZoneInfo.TryFindSystemTimeZoneById(studio.TimeZoneId, out var zone))
            return null;

        var halls = await services.GetRequiredService<IHallRepository>().GetByTenantAsync(tenant, cancellationToken).ConfigureAwait(false);
        var terms = services.GetRequiredService<IRentalTermsRepository>();
        var rentable = new List<SeekHall>();
        foreach (var hall in halls)
        {
            var rental = await terms.ResolveAsync(tenant, hall.Id.Value, cancellationToken).ConfigureAwait(false);
            if (rental is { IsRentable: true })
                rentable.Add(new SeekHall(hall.Capacity, rental, hall.Id.Value, hall.Name));
        }

        return new Space(city.Slug, studio.TimeZoneId, zone, rentable);
    }

    // A hall for rent, with the terms that price it.
    internal sealed record SeekHall(int Capacity, RentalTerms Terms, Guid HallId = default, string Name = "");

    // The week the asked days are priced in: a winter one, so no day of it sits on a clock change and the answer does not depend on today.
    private static readonly DateOnly ReferenceMonday = new(2027, 1, 4);

    // Size and price are read against the SAME hall: a big hall that is too dear and a cheap one that is too small do not add up to a fit.
    // The price is the one RentalTerms.PriceOf charges for the asked window on each asked day (the evening and weekend tariff included), per hour,
    // and the dearest of them must be within the ceiling: a request is a fit only if the teacher would not pay above it on any day they asked for.
    internal static bool Fits(HallSeekRequestForHostDto request, IReadOnlyList<SeekHall> halls, TimeZoneInfo zone)
        => FittingHalls(request, halls, zone).Count > 0;

    internal static IReadOnlyList<SeekHall> FittingHalls(HallSeekRequestForHostDto request, IReadOnlyList<SeekHall> halls, TimeZoneInfo zone)
        => halls.Where(h => h.Capacity >= request.People && (request.MaxHourPriceKopecks is not { } ceiling || WithinCeiling(h.Terms, request, ceiling, zone))).ToList();

    private static bool WithinCeiling(RentalTerms terms, HallSeekRequestForHostDto request, long ceiling, TimeZoneInfo zone)
        => StartsOf(request.When).All(start => WithinCeilingAt(terms, request, start, zone));

    // One start: a later window can cross into the evening tariff, so the ceiling is read for the start that is offered, not only for the asked one.
    internal static bool WithinCeilingAt(RentalTerms terms, HallSeekRequestForHostDto request, TimeOnly start, TimeZoneInfo zone)
        => request.MaxHourPriceKopecks is not { } ceiling
            || DearestPrice(terms, request.When, start, (int)request.Duration, zone) * 60 <= ceiling * (int)request.Duration;

    // What one occurrence costs at this start: the dearest of the asked days of the reference week.
    internal static long DearestPrice(RentalTerms terms, HallSeekWhen when, TimeOnly start, int minutes, TimeZoneInfo zone)
    {
        long dearest = 0;
        foreach (var (day, offset) in Days)
        {
            if ((when.Days & day) == 0)
                continue;

            var local = ReferenceMonday.AddDays(offset).ToDateTime(start);
            var startUtc = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(local, zone), TimeSpan.Zero);
            dearest = Math.Max(dearest, terms.PriceOf(startUtc, startUtc.AddMinutes(minutes), zone));
        }

        return dearest;
    }

    private static readonly (HallSeekDays Day, int Offset)[] Days =
    [
        (HallSeekDays.Monday, 0), (HallSeekDays.Tuesday, 1), (HallSeekDays.Wednesday, 2), (HallSeekDays.Thursday, 3),
        (HallSeekDays.Friday, 4), (HallSeekDays.Saturday, 5), (HallSeekDays.Sunday, 6),
    ];

    // The asked start, or one for each part of the day the teacher named (a morning, a day and an evening hour).
    private static IEnumerable<TimeOnly> StartsOf(HallSeekWhen when)
    {
        if (when.Time is { } time)
        {
            yield return time;
            yield break;
        }

        if ((when.Parts & HallSeekPartsOfDay.Morning) != 0)
            yield return new TimeOnly(9, 0);
        if ((when.Parts & HallSeekPartsOfDay.Day) != 0)
            yield return new TimeOnly(13, 0);
        if ((when.Parts & HallSeekPartsOfDay.Evening) != 0)
            yield return new TimeOnly(19, 0);
    }

    // The starts the host may offer: the asked one and the half hour after it (the board's «19:00–20:30» and «19:30–21:00»); for a part of the day, its first hour and the half hour after.
    internal static IReadOnlyList<TimeOnly> StartOptions(HallSeekWhen when)
    {
        var first = StartsOf(when).First();
        var later = first.AddMinutes(30);
        return later > first ? [first, later] : [first];
    }

    private const int MinimumSeriesDates = 3;

    // The last date of a weekly offer (owner ruling 7 Dec): the end of the month the series begins in, but when fewer than three dates of the asked days remain
    // until it, the end of the next month — a series of one or two classes is not a series.
    public static DateOnly SeriesEnd(HallSeekDays days, DateOnly first)
    {
        var monthEnd = new DateOnly(first.Year, first.Month, DateTime.DaysInMonth(first.Year, first.Month));
        var dates = 0;
        for (var date = first; date <= monthEnd; date = date.AddDays(1))
            if ((days & Days[((int)date.DayOfWeek + 6) % 7].Day) != 0)
                dates++;

        if (dates >= MinimumSeriesDates)
            return monthEnd;

        var next = monthEnd.AddDays(1);
        return new DateOnly(next.Year, next.Month, DateTime.DaysInMonth(next.Year, next.Month));
    }

    // The first date after today that falls on one of the asked days: a rental cannot begin on a day that has started.
    internal static DateOnly FirstDateOf(HallSeekDays days, DateOnly today)
    {
        for (var date = today.AddDays(1); ; date = date.AddDays(1))
        {
            var day = Days[((int)date.DayOfWeek + 6) % 7].Day;
            if ((days & day) != 0)
                return date;
        }
    }
}
