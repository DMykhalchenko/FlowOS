// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Attendance;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Profile;

namespace FlowOS.Web.Feed;

// Adapts the Scheduling FeedSlotDto projection into UI feed items, batch-resolving studio names and
// the place a class happens in (#2530).
internal static class FeedSlotMapper
{
    public static async Task<IReadOnlyList<IEventFeedItem>> MapAsync(
        IReadOnlyList<FeedSlotDto> slots,
        ITenantRepository tenants,
        IHallRepository halls,
        // #5565 — the instructor's face. Every row this mapper produces left InstructorPhotoUrl at its
        // null default, so «Актуальне» drew the monogram for a teacher whose photo «Обране» rendered one
        // cell away. Batched, not per row: a feed load is one query for all the faces in it (#2681).
        IPersonAvatarClient personAvatar,
        CancellationToken cancellationToken,
        // #3110 — present-count per slot for a PAST class the viewer RUNS. Supplied only by the commitment
        // sources ("classes I ran"); default empty leaves RunAttendedCount null → plain «Відбулося», so the
        // forward-schedule callers (HostFeedSource/TeacherFeedSource) are unchanged.
        IReadOnlyDictionary<Guid, int>? attendedBySlot = null,
        // #6139 — resolves each slot's OWN discipline slug to an accent element, so the row's colour comes
        // from the class being shown rather than falling through to FlowCard's stable-hash guess (every row
        // through this mapper left AccentElement unset until now). Optional/trailing so existing positional
        // callers are unaffected; null keeps today's fallback for a caller with no taxonomy in scope.
        IDisciplineTaxonomyReader? taxonomy = null)
    {
        if (slots.Count == 0)
            return [];

        // #4952 — a venue-less slot has no tenant/studio to resolve; it renders with an empty studio name
        // and no city, matching the "no sealed occurrence contributes nothing" convention below.
        var studios = new Dictionary<Guid, (string Name, string? City)>();
        foreach (var tenantId in slots.Where(s => s.TenantId.HasValue).Select(s => s.TenantId!.Value).Distinct())
        {
            var tenant = await tenants.FindAsync(new TenantId(tenantId), cancellationToken).ConfigureAwait(false);
            studios[tenantId] = (tenant?.Name ?? string.Empty, tenant?.AddressLocality);
        }

        var hallNames = await ResolveHallNamesAsync(slots, halls, cancellationToken).ConfigureAwait(false);

        // Only people who HAVE a face come back — a missing key is «no photo», which FlowCard already
        // renders as the initial-letter fallback.
        var faces = await personAvatar
            .GetManyAsync(
                [.. slots
                    .Where(s => s.InstructorActorId.HasValue)
                    .Select(s => new PlatformActorId(s.InstructorActorId!.Value))
                    .Distinct()],
                cancellationToken)
            .ConfigureAwait(false);

        return slots
            .Select(s =>
            {
                var (studioName, city) = s.TenantId is { } tid
                    ? studios.GetValueOrDefault(tid, (string.Empty, (string?)null))
                    : (string.Empty, (string?)null);
                int? attended = attendedBySlot is not null && attendedBySlot.TryGetValue(s.Id, out var count)
                    ? count
                    : null;
                var face = s.InstructorActorId is { } actorId && faces.TryGetValue(actorId, out var avatarRef)
                    ? avatarRef
                    : null;
                var element = s.Discipline is { Length: > 0 } d && taxonomy is not null && taxonomy.TryGetElement(d, out var el)
                    ? el
                    : null;
                return (IEventFeedItem)new FeedEventItemDto(
                    s.Id,
                    s.Title,
                    s.StartUtc,
                    s.EndUtc,
                    studioName,
                    s.InstructorDisplayName,
                    CapacityTotal: s.CapacityTotal,
                    // A bare media ref, not a URL — FlowCard builds /media/{ref} itself, and the field
                    // name is the contract: a *Ref is a key, only a *Url carries the prefix (#3328).
                    InstructorPhotoUrl: face,
                    Location: Place(s.HallId, hallNames, city, s.Format == nameof(FlowOS.BuildingBlocks.Domain.Online.ClassFormat.Online)),
                    AttendedCount: attended,
                    DisciplineElement: element,
                    DisciplineKey: s.Discipline is { Length: > 0 } key ? key : null,
                    SecondDisciplineKey: s.SecondDiscipline is { Length: > 0 } second ? second : null,
                    Format: ParseFormat(s.Format),
                    OriginalStart: s.OriginalStart,
                    ResumeAt: s.ResumeAtUtc,
                    Cancelled: s.Status == nameof(FlowOS.Modules.Scheduling.Domain.Entities.ScheduleSlotStatus.Cancelled),
                    Draft: s.Status == nameof(FlowOS.Modules.Scheduling.Domain.Entities.ScheduleSlotStatus.Draft),
                    MovedPending: s.Status == nameof(FlowOS.Modules.Scheduling.Domain.Entities.ScheduleSlotStatus.MovedPending),
                    InAlarm: s.Status == nameof(FlowOS.Modules.Scheduling.Domain.Entities.ScheduleSlotStatus.Alarm),
                    AlarmSince: s.AlarmSinceUtc,
                    SpaceId: s.TenantId,
                    LeaderReplaced: s.LeaderReplaced,
                    SeekingReplacement: s.SeekingReplacement,
                    IsIndividual: s.EventType == nameof(FlowOS.Modules.Scheduling.Domain.Entities.ScheduleEventType.Individual));
            })
            .ToList();
    }

    // The DTO carries the ClassFormat as its NAME so no consumer needs Scheduling.Domain; a name this build does not know — and a number, which Enum.TryParse would accept — reads
    // as in-person, the row's default.
    internal static FlowOS.BuildingBlocks.Domain.Online.ClassFormat ParseFormat(string name) =>
        Enum.GetNames<FlowOS.BuildingBlocks.Domain.Online.ClassFormat>().Contains(name)
            ? Enum.Parse<FlowOS.BuildingBlocks.Domain.Online.ClassFormat>(name)
            : FlowOS.BuildingBlocks.Domain.Online.ClassFormat.InPerson;

    // #3110 — the present-count for each PAST slot the viewer RUNS, keyed by slot id, for the two
    // commitment sources to hand to MapAsync. Only past slots are resolved (a future class has no
    // attendance), grouped by tenant because a teacher's classes span studios. A slot with no sealed
    // occurrence contributes nothing, so its row keeps «Відбулося».
    public static async Task<IReadOnlyDictionary<Guid, int>> ResolveAttendedCountsAsync(
        IReadOnlyList<FeedSlotDto> slots,
        ISlotAttendanceProjectionClient attendance,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        var result = new Dictionary<Guid, int>();
        // #4952 — a venue-less slot has no tenant to resolve attendance against; it keeps its default
        // «Відбулося» like any slot with no sealed occurrence.
        foreach (var byTenant in slots.Where(s => s.EndUtc <= now && s.TenantId.HasValue).GroupBy(s => s.TenantId!.Value))
        {
            var slotIds = byTenant.Select(s => s.Id).Distinct().ToList();
            var outcomes = await attendance.ForSlotsAsync(byTenant.Key, slotIds, cancellationToken).ConfigureAwait(false);
            foreach (var (slotId, outcome) in outcomes)
            {
                if (outcome.PresentCount is { } count)
                    result[slotId] = count;
            }
        }
        return result;
    }

    // The hall when the class has one, the studio's city otherwise. Which of the two is useful depends on
    // who is reading: in your own studio's feed the hall is what you need (you know the studio); in a feed
    // of studios you have never visited, the city is what tells you whether you can get there. The hall is
    // the more specific of the two, so it wins when both are known.
    // #6978 — an ONLINE class happens nowhere a map could show: it has no hall, and the studio's city would
    // tell a reader it can be reached on foot. No place is the honest answer.
    internal static string? Place(Guid? hallId, IReadOnlyDictionary<Guid, string> hallNames, string? city, bool isOnline = false)
    {
        if (isOnline)
            return null;

        if (hallId is { } id && hallNames.TryGetValue(id, out var hall) && !string.IsNullOrWhiteSpace(hall))
            return hall;

        return string.IsNullOrWhiteSpace(city) ? null : city;
    }

    private static async Task<IReadOnlyDictionary<Guid, string>> ResolveHallNamesAsync(
        IReadOnlyList<FeedSlotDto> slots, IHallRepository halls, CancellationToken cancellationToken)
    {
        var names = new Dictionary<Guid, string>();

        // Halls are tenant-scoped, so they resolve per tenant rather than by a flat id lookup — one read
        // per studio in the window, not one per slot. A venue-less slot has neither, so it drops out here.
        foreach (var tenantId in slots.Where(s => s.HallId.HasValue && s.TenantId.HasValue).Select(s => s.TenantId!.Value).Distinct())
        {
            var tenantHalls = await halls
                .GetByTenantAsync(new TenantId(tenantId), cancellationToken)
                .ConfigureAwait(false);

            foreach (var hall in tenantHalls)
                names[hall.Id.Value] = hall.Name;
        }

        return names;
    }
}
