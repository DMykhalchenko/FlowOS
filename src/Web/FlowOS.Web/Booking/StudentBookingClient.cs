// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Booking;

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

        // #2965 — resolve the actor to every CRM client they are (one per studio they belong to); a booking
        // is stored under that per-tenant CRM client id, never the actor id. No linked client ⇒ no bookings.
        var clients = await clientRepo.GetByLinkedActorAcrossTenantsAsync(actorId, cancellationToken).ConfigureAwait(false);
        var bookings = new List<TenantScopedBookingDto>();
        foreach (var client in clients)
        {
            var forClient = await bookingsHandler.HandleAsync(
                new GetClientBookingsAcrossTenantsQuery(new ClientId(client.Id.Value)), cancellationToken).ConfigureAwait(false);
            bookings.AddRange(forClient);
        }

        // #14076 — a class of a teacher, with no space or in a rented hall, is booked as the person, not as a client of a space. An invitation never taken is no booking of theirs.
        var own = await sp.GetRequiredService<IBookingRepository>().FindByActorSubjectAsync(actorId, cancellationToken).ConfigureAwait(false);
        bookings.AddRange(own.Where(b => b.ConfirmedAtUtc is not null).Select(OfThePerson));

        // A booking belongs to exactly one client, so the union has no real duplicates; DistinctBy is a
        // cheap guard, not a dedupe need.
        var deduped = bookings.DistinctBy(b => b.Id).ToList();
        return await DescribeAsync(sp, deduped, cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<ChildBookingDto>> GetChildBookingsAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        if (sp.GetService<IReleaseFlagGate>() is not { } flags || !flags.IsEnabled(ReleaseFlags.MembershipsShared))
            return [];

        var clientRepo = sp.GetRequiredService<IClientRepository>();
        var memberships = sp.GetRequiredService<IMembershipRepository>();
        var bookingRepo = sp.GetRequiredService<IBookingRepository>();
        var names = new Dictionary<Guid, string>();
        var held = new List<TenantScopedBookingDto>();
        foreach (var owner in await clientRepo.GetByLinkedActorAcrossTenantsAsync(actorId, cancellationToken).ConfigureAwait(false))
        {
            var owned = await memberships.GetByClientAsync(owner.TenantId, new MembershipClientId(owner.Id.Value), 0, 100, cancellationToken).ConfigureAwait(false);
            foreach (var membership in owned.Where(m => m.ClientId.Value == owner.Id.Value))
            {
                var children = membership.Members.Where(m => m.IsChild).Select(m => m.ClientId.Value).ToHashSet();
                if (children.Count == 0)
                    continue;

                var drawn = await bookingRepo.GetByMembershipAsync(owner.TenantId, membership.Id.Value, cancellationToken).ConfigureAwait(false);
                foreach (var booking in drawn.Where(b => b.Status == BookingStatus.Confirmed && children.Contains(b.ClientId.Value)))
                {
                    if (!names.ContainsKey(booking.ClientId.Value))
                    {
                        var child = await clientRepo.FindAsync(new(booking.ClientId.Value), owner.TenantId, cancellationToken).ConfigureAwait(false);
                        if (child is null)
                            continue;
                        names[booking.ClientId.Value] = child.FirstName;
                    }

                    held.Add(TenantScopedBookingDto.From(booking));
                }
            }
        }

        var childOf = held.DistinctBy(b => b.Id).ToDictionary(b => b.Id, b => names[b.ClientId]);
        var described = await DescribeAsync(sp, [.. held.DistinctBy(b => b.Id)], cancellationToken).ConfigureAwait(false);
        var now = (sp.GetService<TimeProvider>() ?? TimeProvider.System).GetUtcNow();
        return [.. described.Where(b => b.EndUtc > now).OrderBy(b => b.StartUtc).Select(b => new ChildBookingDto(b, childOf[b.BookingId]))];
    }

    // No space is Guid.Empty: the class of an independent teacher has none (TenantScopedBookingDto.From reads a client's booking and refuses this one).
    private static TenantScopedBookingDto OfThePerson(FlowOS.Modules.Booking.Domain.Entities.Booking b) => new(
        b.Id.Value, b.TenantIdOrNull?.Value ?? Guid.Empty, b.SubjectId, b.SlotId.Value, b.Status.ToString(),
        b.RequestedAtUtc, b.ConfirmedAtUtc, b.CancelledAtUtc, b.CancellationReasonCode, b.MembershipId);

    // A teacher's own class names no instructor of a space: the teacher is its owner.
    private static async Task<Dictionary<Guid, string>> OwnersAsync(IServiceProvider sp, IEnumerable<ScheduleSlot?> slots, CancellationToken cancellationToken)
    {
        var owners = slots
            .Where(s => s is { InstructorId: null, Owner.Kind: SlotOwnerKind.Practitioner })
            .Select(s => new PlatformActorId(s!.Owner.Id))
            .Distinct()
            .ToList();
        return owners.Count == 0
            ? []
            : (await sp.GetRequiredService<IPractitionerProfileRepository>().GetByActorIdsAsync(owners, cancellationToken).ConfigureAwait(false))
                .ToDictionary(p => p.ActorId.Value, p => p.DisplayName);
    }

    private static async Task<List<EnrichedBookingDto>> DescribeAsync(IServiceProvider sp, List<TenantScopedBookingDto> deduped, CancellationToken cancellationToken)
    {
        var tenants = sp.GetRequiredService<ITenantRepository>();
        var slots = sp.GetRequiredService<IScheduleSlotRepository>();
        var instructors = sp.GetRequiredService<IStudioInstructorRepository>();

        var tenantNames = new Dictionary<Guid, string>();
        var slotsById = new Dictionary<Guid, ScheduleSlot?>();
        foreach (var b in deduped)
        {
            if (!slotsById.ContainsKey(b.SlotId))
                slotsById[b.SlotId] = b.TenantId == Guid.Empty
                    ? await slots.FindByIdAsync(new ScheduleSlotId(b.SlotId), cancellationToken).ConfigureAwait(false)
                    : await slots.FindAsync(new ScheduleSlotId(b.SlotId), new TenantId(b.TenantId), cancellationToken).ConfigureAwait(false);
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

        var owners = await OwnersAsync(sp, slotsById.Values, cancellationToken).ConfigureAwait(false);

        var tenantAddresses = new Dictionary<Guid, string?> { [Guid.Empty] = null };
        tenantNames[Guid.Empty] = string.Empty;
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
            var owner = slot is { InstructorId: null, Owner.Kind: SlotOwnerKind.Practitioner } ? slot.Owner.Id : (Guid?)null;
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
                instructor?.DisplayName ?? (owner is { } teacher ? owners.GetValueOrDefault(teacher) : null) ?? string.Empty,
                instructor?.LinkedActorId?.Value ?? owner,
                b.MembershipId,
                IsIndividual: slot?.EventType == ScheduleEventType.Individual,
                Format: slot?.Format.ToString() ?? "InPerson",
                OriginalStart: slot?.OriginalStart,
                ResumeAtUtc: slot?.ResumeAtUtc,
                SlotCancelled: slot?.Status == ScheduleSlotStatus.Cancelled,
                SlotInAlarm: slot?.Status == ScheduleSlotStatus.Alarm,
                StudioAddress: b.TenantId == Guid.Empty ? slot?.Location : tenantAddresses.GetValueOrDefault(b.TenantId),
                LeaderReplaced: slot?.LeaderReplaced ?? false,
                Discipline: slot?.Discipline is { Length: > 0 } discipline ? discipline : null,
                SecondDiscipline: slot is null ? null : FlowOS.Modules.Scheduling.Application.Queries.SlotSecondDiscipline.Of(slot)));
        }
        return result;
    }
}
