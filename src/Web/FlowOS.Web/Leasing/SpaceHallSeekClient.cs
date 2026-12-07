// SPDX-License-Identifier: Apache-2.0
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
    string? Discipline);

public interface ISpaceHallSeekClient
{
    // The tenant is the signed-in host's, passed by the caller from the session. A space that has no city the catalogue knows, or no hall for rent, sees none.
    Task<IReadOnlyList<SpaceHallSeekRow>> ListAsync(TenantId tenant, CancellationToken cancellationToken);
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

        var studio = await services.GetRequiredService<ITenantRepository>().FindAsync(tenant, cancellationToken).ConfigureAwait(false);
        if (studio is null || !services.GetRequiredService<ICityReference>().TryResolveLocality(studio.AddressLocality, out var city))
            return [];

        if (!TimeZoneInfo.TryFindSystemTimeZoneById(studio.TimeZoneId, out var zone))
            return [];

        var halls = await services.GetRequiredService<IHallRepository>().GetByTenantAsync(tenant, cancellationToken).ConfigureAwait(false);
        var terms = services.GetRequiredService<IRentalTermsRepository>();
        var rentable = new List<SeekHall>();
        foreach (var hall in halls)
        {
            var rental = await terms.ResolveAsync(tenant, hall.Id.Value, cancellationToken).ConfigureAwait(false);
            if (rental is { IsRentable: true })
                rentable.Add(new SeekHall(hall.Capacity, rental));
        }

        if (rentable.Count == 0)
            return [];

        // The city's newest MaxRows requests are read first and the size, price and profile filters apply to them: in a very busy city an older
        // request that fits can fall off the list until the newer ones expire (accepted for now; the fit would have to move into the query).
        var requests = await services.GetRequiredService<ListOpenHallSeekRequestsInCitiesHandler>()
            .HandleAsync(new ListOpenHallSeekRequestsInCitiesQuery([city.Slug]), cancellationToken).ConfigureAwait(false);

        var profiles = services.GetRequiredService<IPractitionerProfileRepository>();
        var hidden = await services.GetRequiredService<IPractitionerHiddenActors>().GetAsync(HidingLevels.Everywhere, cancellationToken).ConfigureAwait(false);
        var rows = new List<SpaceHallSeekRow>();
        foreach (var request in requests)
        {
            if (!Fits(request, rentable, zone) || hidden.Hides(request.TeacherActorId))
                continue;

            // A teacher with no public profile cannot be linked to, and the board shows the name as the way to it: such a request is not shown.
            var profile = await profiles.FindByActorAsync(request.TeacherActorId, cancellationToken).ConfigureAwait(false);
            if (profile is not { IsLinkable: true } || string.IsNullOrWhiteSpace(profile.DisplayName))
                continue;

            rows.Add(new SpaceHallSeekRow(
                request.Id, profile.DisplayName.Trim(), profile.Slug.Value, request.When, request.Duration, request.Arrangement,
                request.MaxHourPriceKopecks, request.People, request.Needs, request.Discipline));
        }

        return rows;
    }

    // A hall for rent, with the terms that price it.
    internal sealed record SeekHall(int Capacity, RentalTerms Terms);

    // The week the asked days are priced in: a winter one, so no day of it sits on a clock change and the answer does not depend on today.
    private static readonly DateOnly ReferenceMonday = new(2027, 1, 4);

    // Size and price are read against the SAME hall: a big hall that is too dear and a cheap one that is too small do not add up to a fit.
    // The price is the one RentalTerms.PriceOf charges for the asked window on each asked day (the evening and weekend tariff included), per hour,
    // and the dearest of them must be within the ceiling: a request is a fit only if the teacher would not pay above it on any day they asked for.
    internal static bool Fits(HallSeekRequestForHostDto request, IReadOnlyList<SeekHall> halls, TimeZoneInfo zone)
        => halls.Any(h => h.Capacity >= request.People && (request.MaxHourPriceKopecks is not { } ceiling || WithinCeiling(h.Terms, request, ceiling, zone)));

    private static bool WithinCeiling(RentalTerms terms, HallSeekRequestForHostDto request, long ceiling, TimeZoneInfo zone)
    {
        var minutes = (int)request.Duration;
        foreach (var (day, offset) in Days)
        {
            if ((request.When.Days & day) == 0)
                continue;

            foreach (var start in StartsOf(request.When))
            {
                var local = ReferenceMonday.AddDays(offset).ToDateTime(start);
                var startUtc = new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(local, zone), TimeSpan.Zero);
                var price = terms.PriceOf(startUtc, startUtc.AddMinutes(minutes), zone);
                if (price * 60 > ceiling * minutes)
                    return false;
            }
        }

        return true;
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
}
