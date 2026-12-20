// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Booking;

public sealed record EnrichedBookingDto(
    Guid BookingId,
    Guid TenantId,
    string TenantName,
    Guid SlotId,
    string SlotTitle,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    string Status,
    DateTimeOffset? ConfirmedAtUtc,
    DateTimeOffset? CancelledAtUtc,
    string? CancellationReasonCode,
    // #5565 — a student's own «Актуальне» rows carried neither the instructor's name nor their face:
    // this client never resolved the slot's instructor at all. Null when the slot has no instructor or
    // the instructor record is not linked to an actor.
    string InstructorDisplayName = "",
    Guid? InstructorActorId = null,
    // #5622 — non-null iff this booking's seat was drawn from a MembershipPlan (Booking.MembershipId).
    Guid? MembershipId = null,
    // #6767 — the slot is a one-to-one session; the student's own row says so.
    bool IsIndividual = false,
    // #8134 — the slot's own facts the one-line class row reads, off the ScheduleSlot this client already loads: its format name, when a moved class was first
    // announced (#7307), when a paused one goes on (#7309), and whether the CLASS (not the booking) was cancelled.
    string Format = "InPerson",
    DateTimeOffset? OriginalStart = null,
    DateTimeOffset? ResumeAtUtc = null,
    bool SlotCancelled = false,
    // #8762 — the CLASS is in an alarm now; the strip of board ActualAlarm reads it.
    bool SlotInAlarm = false,
    // #8762 (answer 13) — the studio's street address and city as one line, the destination of «Маршрут»; null when the studio has not given one.
    string? StudioAddress = null,
    // DEC-255 D21-S6 (#7432) — the class's leader is not the one it was made with: the person's row says «Ім'я · заміна».
    bool LeaderReplaced = false,
    // D49-D8 (#7669): the class's discipline slug and, for a class of two, the other one — the calendar's two dots and the discipline filter.
    string? Discipline = null,
    string? SecondDiscipline = null);

public interface IStudentBookingClient
{
    // Cross-tenant by design (#2017) — a student's bookings span studios (mirrors the
    // student feed, DEC-031/033). Keyed by the student's ACTOR: #2965 — a booking is stored under the
    // per-tenant CRM client id (ResolveOrCreateLinkedClient), NOT the actor id, so this resolves the
    // actor to every CRM client they are (one per studio) and unions their bookings. Querying by the raw
    // actor id — the old contract — matched nothing, so a student's own booking was invisible in «Актуальне».
    Task<IReadOnlyList<EnrichedBookingDto>> GetUpcomingBookingsAsync(
        PlatformActorId actorId, CancellationToken cancellationToken);

    Task<IReadOnlyList<EnrichedBookingDto>> GetBookingHistoryAsync(
        PlatformActorId actorId, CancellationToken cancellationToken);

    // #7543 (DEC-299) — has this person ever booked a class, in any studio? The install sheet is offered after the first booking, never at the first sign-in. A default member
    // answering «no», so a double that never reads it needs no change; the real client answers from the same cross-tenant read the feed uses.
    Task<bool> HasBookedAsync(PlatformActorId actorId, CancellationToken cancellationToken) => Task.FromResult(false);

    // #6547 — StudentDetail's «Заняття разом» region (the teacher's own history with THIS student).
    // Booking has no concept of "teacher" at all (it knows SlotId + BookingSubject, tenant-scoped), so
    // there is no Booking-module query to add here — this reuses EnrichAsync's existing cross-tenant
    // client/instructor join (already resolves every booking's InstructorActorId, #5565) and filters by
    // it. Confirmed + past only: a cancelled booking never became a class the two of them shared.
    Task<IReadOnlyList<EnrichedBookingDto>> GetBookingHistoryWithTeacherAsync(
        PlatformActorId studentActorId, PlatformActorId teacherActorId, CancellationToken cancellationToken);
}

public sealed class StudentBookingClient : IStudentBookingClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    // #3138 / ADR-0014 — was constructor-injecting four circuit-lifetime deps (a query handler + three
    // repositories), so every read ran on the circuit's shared DbContext. The feed loads this alongside
    // other components, and their overlapping async reads raced the same context — "A second operation was
    // started on this context instance" (#2453), which failed EnrichAsync and emptied the commitment feed
    // intermittently. Resolve per-operation from a fresh child scope instead, like StudioSettingsClient /
    // SlotAttendanceProjectionClient (#3110).
    public StudentBookingClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<IReadOnlyList<EnrichedBookingDto>> GetUpcomingBookingsAsync(
        PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var enriched = await EnrichAsync(actorId, cancellationToken).ConfigureAwait(false);
        return enriched.Where(b => b.Status == "Confirmed" && b.StartUtc >= now)
            .OrderBy(b => b.StartUtc)
            .ToList();
    }

    public async Task<bool> HasBookedAsync(PlatformActorId actorId, CancellationToken cancellationToken) =>
        (await EnrichAsync(actorId, cancellationToken).ConfigureAwait(false)).Count > 0;

    public async Task<IReadOnlyList<EnrichedBookingDto>> GetBookingHistoryAsync(
        PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var enriched = await EnrichAsync(actorId, cancellationToken).ConfigureAwait(false);
        return enriched.Where(b => b.Status == "Cancelled" || b.StartUtc < now)
            .OrderByDescending(b => b.StartUtc)
            .ToList();
    }

    public async Task<IReadOnlyList<EnrichedBookingDto>> GetBookingHistoryWithTeacherAsync(
        PlatformActorId studentActorId, PlatformActorId teacherActorId, CancellationToken cancellationToken)
    {
        var now = DateTimeOffset.UtcNow;
        var enriched = await EnrichAsync(studentActorId, cancellationToken).ConfigureAwait(false);
        return enriched
            .Where(b => b.Status == "Confirmed" && b.StartUtc < now && b.InstructorActorId == teacherActorId.Value)
            .OrderByDescending(b => b.StartUtc)
            .ToList();
    }

    // «вул. Сагайдачного, 12, Київ»; a studio with only a city gives the city, one with neither gives null — nothing to route to.
    internal static string? AddressLine(string? street, string? locality, string? note = null)
        => FlowOS.Web.Geo.SpaceAddress.Line(street, locality, note);

    private async Task<List<EnrichedBookingDto>> EnrichAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        // One child scope for the whole operation — its reads run sequentially on ITS OWN DbContext, off the
        // circuit's, so nothing on screen can race them (ADR-0014). The same "one scope, sequential reads"
        // shape as CrmAdminClient.GetClientCardAsync.
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var clientRepo = sp.GetRequiredService<IClientRepository>();
        var bookingsHandler = sp.GetRequiredService<GetClientBookingsAcrossTenantsQueryHandler>();
        var tenants = sp.GetRequiredService<ITenantRepository>();
        var slots = sp.GetRequiredService<IScheduleSlotRepository>();
        var instructors = sp.GetRequiredService<IStudioInstructorRepository>();

        // #2965 — resolve the actor to every CRM client they are (one per studio they belong to); a booking
        // is stored under that per-tenant CRM client id, never the actor id. No linked client ⇒ no bookings.
        var clients = await clientRepo.GetByLinkedActorAcrossTenantsAsync(actorId, cancellationToken).ConfigureAwait(false);
        if (clients.Count == 0)
            return [];

        var bookings = new List<TenantScopedBookingDto>();
        foreach (var client in clients)
        {
            var forClient = await bookingsHandler.HandleAsync(
                new GetClientBookingsAcrossTenantsQuery(new ClientId(client.Id.Value)), cancellationToken).ConfigureAwait(false);
            bookings.AddRange(forClient);
        }

        // A booking belongs to exactly one client, so the union has no real duplicates; DistinctBy is a
        // cheap guard, not a dedupe need.
        var deduped = bookings.DistinctBy(b => b.Id).ToList();

        var tenantNames = new Dictionary<Guid, string>();
        var slotsById = new Dictionary<Guid, ScheduleSlot?>();
        foreach (var b in deduped)
        {
            if (!slotsById.ContainsKey(b.SlotId))
                slotsById[b.SlotId] = await slots
                    .FindAsync(new ScheduleSlotId(b.SlotId), new TenantId(b.TenantId), cancellationToken)
                    .ConfigureAwait(false);
        }

        // #5565 — the instructor, batch-resolved same as the role feeds: one query for every distinct
        // instructor across this student's bookings, not one per row.
        var instructorIds = slotsById.Values
            .Where(s => s?.InstructorId is not null)
            .Select(s => s!.InstructorId!.Value)
            .Distinct()
            .ToList();
        var instructorMap = instructorIds.Count == 0
            ? []
            : (await instructors.GetByIdsAsync(instructorIds, cancellationToken).ConfigureAwait(false))
                .ToDictionary(i => i.Id);

        var tenantAddresses = new Dictionary<Guid, string?>();
        var result = new List<EnrichedBookingDto>(deduped.Count);
        foreach (var b in deduped)
        {
            var tenantId = new TenantId(b.TenantId);
            if (!tenantNames.TryGetValue(b.TenantId, out var tenantName))
            {
                var tenant = await tenants.FindAsync(tenantId, cancellationToken).ConfigureAwait(false);
                tenantName = tenant?.Name ?? string.Empty;
                tenantNames[b.TenantId] = tenantName;
                tenantAddresses[b.TenantId] = AddressLine(tenant?.StreetAddress, tenant?.AddressLocality, tenant?.AddressNote);
            }

            var slot = slotsById[b.SlotId];
            var instructor = slot?.InstructorId is { } instructorId && instructorMap.TryGetValue(instructorId, out var inst)
                ? inst
                : null;
            result.Add(new EnrichedBookingDto(
                b.Id,
                b.TenantId,
                tenantName,
                b.SlotId,
                slot?.Title ?? "Class",
                slot?.ScheduledRange.StartUtc ?? DateTimeOffset.MinValue,
                slot?.ScheduledRange.EndUtc ?? DateTimeOffset.MinValue,
                b.Status,
                b.ConfirmedAtUtc,
                b.CancelledAtUtc,
                b.CancellationReasonCode,
                instructor?.DisplayName ?? string.Empty,
                instructor?.LinkedActorId?.Value,
                b.MembershipId,
                IsIndividual: slot?.EventType == ScheduleEventType.Individual,
                Format: slot?.Format.ToString() ?? "InPerson",
                OriginalStart: slot?.OriginalStart,
                ResumeAtUtc: slot?.ResumeAtUtc,
                SlotCancelled: slot?.Status == ScheduleSlotStatus.Cancelled,
                SlotInAlarm: slot?.Status == ScheduleSlotStatus.Alarm,
                StudioAddress: tenantAddresses.GetValueOrDefault(b.TenantId),
                LeaderReplaced: slot?.LeaderReplaced ?? false,
                Discipline: slot?.Discipline is { Length: > 0 } discipline ? discipline : null,
                SecondDiscipline: slot is null ? null : FlowOS.Modules.Scheduling.Application.Queries.SlotSecondDiscipline.Of(slot)));
        }
        return result;
    }
}
