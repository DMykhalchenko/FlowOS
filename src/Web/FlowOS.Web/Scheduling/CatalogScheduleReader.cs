// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;

namespace FlowOS.Web.Scheduling;

/// <summary>
/// #7573 — the batch read behind a catalog page. Composed here because it needs Scheduling (the open classes and the hall hours), Booking (how many
/// seats are taken), Platform (the space's name, zone and mode) and Leasing (what a hall is let for), and none may reference another.
/// </summary>
/// <remarks>
/// Reads, for the whole page: ONE platform-wide read of the open classes of the next <see cref="WindowDays"/> days, ONE batch count of confirmed bookings
/// for the classes that survive the per-subject cut, and one tenant lookup per distinct space. The free windows of an hourly-rental space cost one
/// occupancy read per offered hall, bounded by the page's spaces; nothing is read per card for a teacher.
/// </remarks>
internal sealed class CatalogScheduleReader
{
    public const int WindowDays = 14;

    // Enough that «Онлайн» and «Є місця сьогодні» see past the two cards, few enough that the seat count stays one small batch.
    private const int PerSubjectCut = 30;

    private readonly IServiceProvider _sp;

    public CatalogScheduleReader(IServiceProvider sp) => _sp = sp;

    public async Task<CatalogSchedule> ReadAsync(CatalogScheduleRequest request, CancellationToken cancellationToken)
    {
        var actors = request.ActorIds.ToHashSet();
        var tenants = request.TenantIds.ToHashSet();
        if (actors.Count == 0 && tenants.Count == 0)
            return new CatalogSchedule(new Dictionary<Guid, CatalogSubjectSchedule>(), new Dictionary<Guid, CatalogSubjectSchedule>());

        var now = request.NowUtc;
        var open = await _sp.GetRequiredService<GetPublicOpenSlotsHandler>()
            .HandleAsync(new GetPublicOpenSlotsQuery(now, now.AddDays(WindowDays)), cancellationToken).ConfigureAwait(false);

        var byActor = actors.ToDictionary(a => a, _ => new List<PublicSlotDto>());
        var byTenant = tenants.ToDictionary(t => t, _ => new List<PublicSlotDto>());
        foreach (var slot in open.OrderBy(s => s.StartUtc))
        {
            foreach (var actor in new[] { slot.InstructorActorId, slot.OwnerActorId }.OfType<Guid>().Distinct())
                if (byActor.TryGetValue(actor, out var mine) && mine.Count < PerSubjectCut)
                    mine.Add(slot);

            if (slot.TenantId is { } tenantId && byTenant.TryGetValue(tenantId, out var theirs) && theirs.Count < PerSubjectCut)
                theirs.Add(slot);
        }

        var chosen = byActor.Values.Concat(byTenant.Values).SelectMany(l => l).DistinctBy(s => s.SlotId).ToList();
        var confirmed = chosen.Count == 0
            ? new Dictionary<BookingSlotId, int>()
            : await _sp.GetRequiredService<IBookingRepository>()
                .CountConfirmedForSlotsAsync([.. chosen.Select(s => new BookingSlotId(s.SlotId))], cancellationToken).ConfigureAwait(false);

        var repo = _sp.GetRequiredService<ITenantRepository>();
        var known = new Dictionary<Guid, Tenant>();
        foreach (var id in tenants.Concat(chosen.Where(s => s.TenantId.HasValue).Select(s => s.TenantId!.Value)).Distinct())
            if (await repo.FindAsync(new TenantId(id), cancellationToken).ConfigureAwait(false) is { } tenant)
                known[id] = tenant;

        var hallNames = new Dictionary<Guid, string>();
        if (request.WithHallNames)
        {
            var halls = _sp.GetRequiredService<IHallRepository>();
            foreach (var id in chosen.Where(s => s.HallId.HasValue && s.TenantId.HasValue).Select(s => s.TenantId!.Value).Distinct())
                foreach (var hall in await halls.GetByTenantAsync(new TenantId(id), cancellationToken).ConfigureAwait(false))
                    hallNames[hall.Id.Value] = hall.Name;
        }

        CatalogClass ToClass(PublicSlotDto s)
        {
            known.TryGetValue(s.TenantId ?? Guid.Empty, out var studio);
            var zone = ZoneOf(studio);
            var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
            var starts = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(s.StartUtc, zone).DateTime);
            return new CatalogClass(
                s.SlotId, studio?.Slug, studio?.Name, s.Title, s.StartUtc, s.EndUtc, s.InstructorDisplayName, s.Capacity,
                CatalogScheduleComposer.FreePlaces(s.Capacity, confirmed.GetValueOrDefault(new BookingSlotId(s.SlotId))),
                s.PriceKopecks, string.Equals(s.Format, "Online", StringComparison.OrdinalIgnoreCase), starts == today,
                s.HallId is { } hallId ? hallNames.GetValueOrDefault(hallId) : null);
        }

        // A slot of a space that no longer resolves is dropped rather than shown without a door to book through.
        bool Resolves(PublicSlotDto s) => s.TenantId is not { } id || known.ContainsKey(id);

        var weekEnd = WeekEndOf(now);
        var actorResult = byActor.ToDictionary(
            kv => kv.Key, kv => CatalogScheduleComposer.ForSubject(kv.Value.Where(Resolves).Select(ToClass), rental: null, weekEnd));

        var tenantResult = new Dictionary<Guid, CatalogSubjectSchedule>();
        foreach (var (tenantId, slots) in byTenant)
        {
            var rental = known.TryGetValue(tenantId, out var space) ? await RentalOfAsync(_sp, space, now, cancellationToken).ConfigureAwait(false) : null;
            tenantResult[tenantId] = CatalogScheduleComposer.ForSubject(slots.Where(Resolves).Select(ToClass), rental, weekEnd);
        }

        return new CatalogSchedule(actorResult, tenantResult);
    }

    // The accent of a space let by the hour (D19-S7): only «Оренда» and «Обидва» offer hours, and only halls the studio publishes for rent.
    // No searcher is asked about, so «free for you by agreement» is never read on an anonymous page.
    internal static async Task<CatalogRental?> RentalOfAsync(IServiceProvider sp, Tenant space, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (space.OperatingMode == OperatingMode.OwnSchedule)
            return null;

        var offered = await sp.GetRequiredService<ListOfferedHallsHandler>()
            .HandleAsync(new ListOfferedHallsQuery(space.Id, new PlatformActorId(Guid.Empty)), cancellationToken).ConfigureAwait(false);
        if (offered.Count == 0)
            return null;

        var halls = (await sp.GetRequiredService<IHallRepository>().GetByTenantAsync(space.Id, cancellationToken).ConfigureAwait(false))
            .ToDictionary(h => h.Id.Value);
        var zone = ZoneOf(space);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
        var occupancy = sp.GetRequiredService<GetHallOccupancyHandler>();

        var windows = new List<CatalogFreeWindow>();
        var freeHours = new HashSet<DateTimeOffset>();
        foreach (var hall in offered.Where(o => halls.ContainsKey(o.HallId)))
        {
            var days = await occupancy.HandleAsync(
                new GetHallOccupancyQuery(space.Id, new HallId(hall.HallId), today, 1, space.TimeZoneId, now, OfferedHoursOf(hall)),
                cancellationToken).ConfigureAwait(false);
            foreach (var h in days[0].Hours.Where(h => h.Kind == HallHourKind.Free))
                freeHours.Add(h.StartUtc);

            foreach (var (start, end) in CatalogScheduleComposer.FreeRuns(days[0].Hours))
            {
                var evening = TimeOnly.FromDateTime(TimeZoneInfo.ConvertTime(start, zone).DateTime) >= hall.EveningFrom;
                windows.Add(new CatalogFreeWindow(
                    hall.HallId, halls[hall.HallId].Name, start, end, evening ? hall.EveningPriceKopecks : hall.HourPriceKopecks, evening));
            }
        }

        var listed = offered.Where(o => halls.ContainsKey(o.HallId)).ToList();
        return listed.Count == 0
            ? null
            : new CatalogRental(
                listed.Count,
                listed.Max(o => halls[o.HallId].Capacity),
                listed.Min(o => o.HourPriceKopecks),
                freeHours.Count,
                [.. windows.OrderBy(w => w.StartUtc).ThenBy(w => w.HallId).Take(CatalogScheduleComposer.WindowLimit)]);
    }

    // Next Monday 00:00 in the default zone: one week boundary for every subject of the page.
    private static DateTimeOffset WeekEndOf(DateTimeOffset now)
    {
        var zone = ZoneOf(null);
        var today = TimeZoneInfo.ConvertTime(now, zone).Date;
        var monday = today.AddDays(7 - ((int)today.DayOfWeek + 6) % 7);
        return new DateTimeOffset(monday, zone.GetUtcOffset(monday));
    }

    private static TimeZoneInfo ZoneOf(Tenant? space)
        => TimeZoneInfo.TryFindSystemTimeZoneById(space?.TimeZoneId ?? Tenant.DefaultTimeZoneId, out var zone) ? zone : TimeZoneInfo.Utc;

    private static Dictionary<DayOfWeek, OfferedSpan> OfferedHoursOf(OfferedHall hall)
        => Enum.GetValues<DayOfWeek>()
            .Select(d => (Day: d, Span: hall.Hours.SpanOf(d)))
            .Where(x => x.Span is not null)
            .ToDictionary(x => x.Day, x => new OfferedSpan(x.Span!.Value.FromMinutes, x.Span.Value.ToMinutes));
}
