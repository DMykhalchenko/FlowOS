// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.Rentals;
using FlowOS.Modules.Platform.Application.Tenants;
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

/// <summary>#7360 — the Web seam of «Зали» inside the space's «Розклад». The tenant is the signed-in host's, passed by the caller from the session and never read from a field.</summary>
public interface ISpaceHallsClient
{
    Task<bool> HasHallsAsync(TenantId tenant, CancellationToken cancellationToken);

    Task<SpaceHallsOverview> GetAsync(TenantId tenant, CancellationToken cancellationToken);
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
