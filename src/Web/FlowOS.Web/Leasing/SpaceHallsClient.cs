// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.Rentals;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Leasing;

/// <summary>One DI scope per call, like <see cref="FindHallClient"/> (ADR-0014).</summary>
public sealed class SpaceHallsClient : ISpaceHallsClient
{
    public const int StripFromHour = 7;
    public const int StripToHour = 22;
    public const int WeekDays = 7;

    private readonly IServiceScopeFactory _scopes;

    public SpaceHallsClient(IServiceScopeFactory scopes) => _scopes = scopes;

    public async Task<bool> HasHallsAsync(TenantId tenant, CancellationToken cancellationToken)
    {
        using var scope = _scopes.CreateScope();
        var halls = await scope.ServiceProvider.GetRequiredService<IHallRepository>().GetByTenantAsync(tenant, cancellationToken).ConfigureAwait(false);
        return halls.Count > 0;
    }

    public async Task<SpaceHallsOverview> GetAsync(TenantId tenant, CancellationToken cancellationToken)
    {
        using var scope = _scopes.CreateScope();
        var services = scope.ServiceProvider;

        var studio = await services.GetRequiredService<ITenantRepository>().FindAsync(tenant, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("hall_rental.hall_not_rentable");
        var zone = TimeZoneInfo.FindSystemTimeZoneById(studio.TimeZoneId);
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow();
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).Date);

        var halls = await services.GetRequiredService<IHallRepository>().GetByTenantAsync(tenant, cancellationToken).ConfigureAwait(false);
        var terms = services.GetRequiredService<IRentalTermsRepository>();
        var occupancy = services.GetRequiredService<GetHallOccupancyHandler>();

        var result = new List<SpaceHall>(halls.Count);
        foreach (var hall in halls.OrderBy(h => h.CreatedAtUtc))
        {
            var rental = await terms.ResolveAsync(tenant, hall.Id.Value, cancellationToken).ConfigureAwait(false);
            var rentable = rental is { IsRentable: true };

            // A hall that is not for rent offers no hour at all: nothing is Free on its strip, only its own schedule shows.
            var offered = rentable ? OfferedHoursOf(rental!.Hours) : new Dictionary<DayOfWeek, OfferedSpan>();
            var days = await occupancy
                .HandleAsync(new GetHallOccupancyQuery(tenant, hall.Id, today, WeekDays, studio.TimeZoneId, now, offered), cancellationToken)
                .ConfigureAwait(false);

            result.Add(new SpaceHall(
                hall.Id.Value, hall.Name, hall.Capacity, rentable,
                rentable ? rental!.HourPriceKopecks : 0, rentable ? rental!.EveningPriceKopecks : 0,
                [.. days.Select(d => StripDay(d, zone))]));
        }

        return new SpaceHallsOverview([.. Enumerable.Range(0, WeekDays).Select(today.AddDays)], result);
    }

    public async Task<IReadOnlyList<HallRequestRow>> PendingRequestsAsync(TenantId tenant, CancellationToken cancellationToken)
    {
        using var scope = _scopes.CreateScope();
        var services = scope.ServiceProvider;

        var studio = await services.GetRequiredService<ITenantRepository>().FindAsync(tenant, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("hall_rental.hall_not_rentable");
        var zone = TimeZoneInfo.FindSystemTimeZoneById(studio.TimeZoneId);
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow();

        // Asked of the domain, not copied from the old screen: HallRentalRequest.Confirm refuses a request that is no longer Pending and one whose window has begun,
        // so a request in either state is not offered a «Підтвердити» that the domain would turn down.
        var requests = (await services.GetRequiredService<IHallRentalRequestRepository>().ListForLandlordAsync(tenant, cancellationToken).ConfigureAwait(false))
            .Where(r => r.Status == HallRentalStatus.Pending && r.WindowStartUtc > now)
            .OrderBy(r => r.WindowStartUtc)
            .ToList();
        if (requests.Count == 0)
            return [];

        var halls = (await services.GetRequiredService<IHallRepository>().GetByTenantAsync(tenant, cancellationToken).ConfigureAwait(false))
            .ToDictionary(h => h.Id.Value, h => h.Name);
        var profiles = services.GetRequiredService<IPractitionerProfileRepository>();
        var names = new Dictionary<FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId, string?>();
        foreach (var actor in requests.Select(r => r.RequesterActorId).Distinct())
            names[actor] = ShortNameOf((await profiles.FindByActorAsync(actor, cancellationToken).ConfigureAwait(false))?.DisplayName);

        return
        [
            .. requests.Select(r => new HallRequestRow(
                r.Id.Value, r.HallId, halls.GetValueOrDefault(r.HallId, string.Empty), names[r.RequesterActorId],
                TimeZoneInfo.ConvertTime(r.WindowStartUtc, zone), TimeZoneInfo.ConvertTime(r.WindowEndUtc, zone))),
        ];
    }

    public async Task<HallRequestDetail?> PendingRequestAsync(TenantId tenant, Guid requestId, CancellationToken cancellationToken)
    {
        using var scope = _scopes.CreateScope();
        var services = scope.ServiceProvider;

        var request = await services.GetRequiredService<IHallRentalRequestRepository>()
            .FindAsync(tenant, new HallRentalRequestId(requestId), cancellationToken).ConfigureAwait(false);
        if (request is not { Status: HallRentalStatus.Pending } || request.WindowStartUtc <= services.GetRequiredService<TimeProvider>().GetUtcNow())
            return null;

        var studio = await services.GetRequiredService<ITenantRepository>().FindAsync(tenant, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("hall_rental.not_found");
        var zone = TimeZoneInfo.FindSystemTimeZoneById(studio.TimeZoneId);
        var halls = await services.GetRequiredService<IHallRepository>().GetByTenantAsync(tenant, cancellationToken).ConfigureAwait(false);
        var terms = await services.GetRequiredService<IRentalTermsRepository>().ResolveAsync(tenant, request.HallId, cancellationToken).ConfigureAwait(false);
        var profile = await services.GetRequiredService<IPractitionerProfileRepository>().FindByActorAsync(request.RequesterActorId, cancellationToken).ConfigureAwait(false);

        var teacher = request.RequesterActorId;
        var held = await services.GetRequiredService<GetConductedClassCountQueryHandler>()
            .HandleAsync(new GetConductedClassCountQuery(TrustSubjectRef.From(teacher)), cancellationToken).ConfigureAwait(false);
        // The page itself decides whether it answers (suspended, locked account); a slug that looks like a phone is never put in an address.
        var page = profile is { IsLinkable: true }
            ? await services.GetRequiredService<GetPublicProfileBySlugHandler>().HandleAsync(new GetPublicProfileBySlugQuery(profile.Slug.Value), cancellationToken).ConfigureAwait(false)
            : null;

        return new HallRequestDetail(
            request.Id.Value,
            halls.FirstOrDefault(h => h.Id.Value == request.HallId)?.Name ?? string.Empty,
            string.IsNullOrWhiteSpace(profile?.DisplayName) ? null : profile.DisplayName.Trim(),
            TimeZoneInfo.ConvertTime(request.WindowStartUtc, zone),
            TimeZoneInfo.ConvertTime(request.WindowEndUtc, zone),
            // The same sum the confirmation records (HallRentalConfirmation): the terms' price of this window on the studio's clock.
            terms is { IsRentable: true } ? terms.PriceOf(request.WindowStartUtc, request.WindowEndUtc, zone) : null,
            held,
            page is null ? null : profile!.Slug.Value);
    }

    public async Task ConfirmAsync(TenantId tenant, Guid requestId, CancellationToken cancellationToken)
    {
        using var scope = _scopes.CreateScope();
        var services = scope.ServiceProvider;

        var studio = await services.GetRequiredService<ITenantRepository>().FindAsync(tenant, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("hall_rental.not_found");
        await services.GetRequiredService<ConfirmHallRentalHandler>()
            .HandleAsync(new ConfirmHallRentalCommand(tenant, new HallRentalRequestId(requestId), studio.TimeZoneId), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task DeclineAsync(TenantId tenant, Guid requestId, CancellationToken cancellationToken)
    {
        using var scope = _scopes.CreateScope();
        await scope.ServiceProvider.GetRequiredService<DeclineHallRentalHandler>()
            .HandleAsync(new DeclineHallRentalCommand(tenant, new HallRentalRequestId(requestId)), cancellationToken)
            .ConfigureAwait(false);
    }

    // «Марія Бондар» → «Марія Б.»: who, without printing a full name in a one-line row.
    public static string? ShortNameOf(string? name)
    {
        var parts = (name ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return parts.Length switch
        {
            0 => null,
            1 => parts[0],
            _ => $"{parts[0]} {char.ToUpperInvariant(parts[^1][0])}.",
        };
    }

    private static HallStripDay StripDay(HallDayOccupancy day, TimeZoneInfo zone)
    {
        var cells = CellsOf(day.Hours, zone);
        return new HallStripDay(day.Date, cells, cells.Count(c => c == HallCell.Free));
    }

    internal static IReadOnlyList<HallCell> CellsOf(IReadOnlyList<HallHour> hours, TimeZoneInfo zone)
    {
        var byHour = new Dictionary<int, HallCell>();
        foreach (var hour in hours)
            byHour.TryAdd(TimeZoneInfo.ConvertTime(hour.StartUtc, zone).Hour, CellOf(hour.Kind));

        return [.. Enumerable.Range(StripFromHour, StripToHour - StripFromHour).Select(h => byHour.GetValueOrDefault(h, HallCell.Empty))];
    }

    private static HallCell CellOf(HallHourKind kind) => kind switch
    {
        HallHourKind.Free => HallCell.Free,
        HallHourKind.Rented => HallCell.Rented,
        HallHourKind.OwnSchedule => HallCell.OwnSchedule,
        _ => HallCell.Empty,
    };

    private static Dictionary<DayOfWeek, OfferedSpan> OfferedHoursOf(RentalHours hours)
        => Enum.GetValues<DayOfWeek>()
            .Select(d => (Day: d, Span: hours.SpanOf(d)))
            .Where(x => x.Span is not null)
            .ToDictionary(x => x.Day, x => new OfferedSpan(x.Span!.Value.FromMinutes, x.Span.Value.ToMinutes));
}
