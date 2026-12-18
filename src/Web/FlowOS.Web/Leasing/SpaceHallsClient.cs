// SPDX-License-Identifier: Apache-2.0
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

/// <summary>What one hour of a hall's strip is drawn as (D16-R2): free <c>tint</c>, rented <c>take</c>, the space's own schedule <c>ink3</c>. An hour the hall is not
/// offered for — outside its rental hours, or already begun — is <see cref="Empty"/>: no fill, so it is never mistaken for a free hour (owner, Q6, 2026-10-18).</summary>
public enum HallCell
{
    Empty = 0,
    Free = 1,
    Rented = 2,
    OwnSchedule = 3,
}

/// <summary>One day of one hall: <see cref="SpaceHallsClient.StripFromHour"/>–<see cref="SpaceHallsClient.StripToHour"/> as cells, and the free hours WITHIN that strip — the figure under the day
/// counts what the strip shows, so a hall let from 06:00 to 23:00 says 15, not 17 (the number and the picture are one window).</summary>
public sealed record HallStripDay(DateOnly Date, IReadOnlyList<HallCell> Cells, int FreeHours);

/// <summary>A hall of the space. <see cref="Rentable"/> is false for a hall with no rental terms or one switched off («Не здається», Q7): its strip then shows only the own
/// schedule, and it carries no price.</summary>
public sealed record SpaceHall(
    Guid HallId, string Name, int Capacity, bool Rentable, long HourPriceKopecks, long EveningPriceKopecks, IReadOnlyList<HallStripDay> Days);

/// <summary>The week from today on the studio's calendar. <see cref="FreeHoursOf"/> is the figure under a day: the sum of free hours over ALL halls (Q3).</summary>
public sealed record SpaceHallsOverview(IReadOnlyList<DateOnly> Dates, IReadOnlyList<SpaceHall> Halls)
{
    public int FreeHoursOf(DateOnly date) => Halls.Sum(h => h.Days.FirstOrDefault(d => d.Date == date)?.FreeHours ?? 0);
}

/// <summary>A request waiting for the studio's «Підтвердити» (D16-R3). <see cref="StartLocal"/> is the start of the window on the studio's own clock;
/// <see cref="RequesterName"/> is short («Марія Б.») or null when the person has no profile name to show.</summary>
public sealed record HallRequestRow(Guid RequestId, Guid HallId, string HallName, string? RequesterName, DateTimeOffset StartLocal, DateTimeOffset EndLocal);

/// <summary>One request as its sheet shows it (board RentRequest, #11641): who asks by their whole name, the hall, the window on the studio's clock and the rent the confirmation would record —
/// null when the hall no longer has rental terms, which the confirmation itself refuses.</summary>
public sealed record HallRequestDetail(
    Guid RequestId, string HallName, string? RequesterName, DateTimeOffset StartLocal, DateTimeOffset EndLocal, long? PriceKopecks);

/// <summary>#7360 — the Web seam of «Зали» inside the space's «Розклад». The tenant is the signed-in host's, passed by the caller from the session and never read from a field.</summary>
public interface ISpaceHallsClient
{
    Task<bool> HasHallsAsync(TenantId tenant, CancellationToken cancellationToken);

    /// <summary>How many halls the space has — the caption of its card in the «Меню» (board Menu). A count, not the week's overview: the menu opens often and must not build a calendar to say «2 зали».</summary>
    Task<int> CountHallsAsync(TenantId tenant, CancellationToken cancellationToken);

    Task<SpaceHallsOverview> GetAsync(TenantId tenant, CancellationToken cancellationToken);

    /// <summary>The requests that still wait for the studio and can still be confirmed, soonest window first. Under automatic confirmation there are none: a request is
    /// confirmed in the same unit of work as the asking (D16-R3).</summary>
    Task<IReadOnlyList<HallRequestRow>> PendingRequestsAsync(TenantId tenant, CancellationToken cancellationToken);

    /// <summary>The one request a row of «Потребує дії» names; null once it can no longer be confirmed (answered, cancelled, its window begun) or is not this studio's.</summary>
    Task<HallRequestDetail?> PendingRequestAsync(TenantId tenant, Guid requestId, CancellationToken cancellationToken);

    /// <summary>Confirms through the hall-rental command; a refusal (<c>hall_rental.window_taken</c>, <c>not_pending</c>, …) travels as its code.</summary>
    Task ConfirmAsync(TenantId tenant, Guid requestId, CancellationToken cancellationToken);

    /// <summary>The studio refuses a pending request (D18-H2 «Відхилити»): the hours are free again and the teacher is told. A refusal (<c>hall_rental.already_terminal</c>, <c>not_found</c>, …) travels as its code.</summary>
    Task DeclineAsync(TenantId tenant, Guid requestId, CancellationToken cancellationToken);
}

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

    public async Task<int> CountHallsAsync(TenantId tenant, CancellationToken cancellationToken)
    {
        using var scope = _scopes.CreateScope();
        var halls = await scope.ServiceProvider.GetRequiredService<IHallRepository>().GetByTenantAsync(tenant, cancellationToken).ConfigureAwait(false);
        return halls.Count;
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

        return new HallRequestDetail(
            request.Id.Value,
            halls.FirstOrDefault(h => h.Id.Value == request.HallId)?.Name ?? string.Empty,
            string.IsNullOrWhiteSpace(profile?.DisplayName) ? null : profile.DisplayName.Trim(),
            TimeZoneInfo.ConvertTime(request.WindowStartUtc, zone),
            TimeZoneInfo.ConvertTime(request.WindowEndUtc, zone),
            // The same sum the confirmation records (HallRentalConfirmation): the terms' price of this window on the studio's clock.
            terms is { IsRentable: true } ? terms.PriceOf(request.WindowStartUtc, request.WindowEndUtc, zone) : null);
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
