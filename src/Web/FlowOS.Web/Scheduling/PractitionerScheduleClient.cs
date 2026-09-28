// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Scheduling;

public interface IPractitionerScheduleClient
{
    Task<IReadOnlyList<PractitionerCalendarDayDto>> GetCalendarAsync(
        PlatformActorId actorId,
        IReadOnlyList<TenantId> tenantIds,
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<ScheduleSlotDto>> GetUnclaimedOpenSlotsAsync(
        TenantId tenantId,
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken);

    Task<ScheduleSlotDto> ClaimSlotAsync(
        TenantId tenantId,
        Guid slotId,
        PlatformActorId practitionerActorId,
        CancellationToken cancellationToken);
}

// Each operation resolves its handlers from a fresh DI child scope instead of constructor-injecting
// them, so overlapping calls from a page and its children never share (and race on) the one
// circuit-scoped DbContext — the hazard behind #2453/#3396. See ADR-0014, #3454.
public sealed class PractitionerScheduleClient : IPractitionerScheduleClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public PractitionerScheduleClient(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
    }

    public async Task<IReadOnlyList<PractitionerCalendarDayDto>> GetCalendarAsync(
        PlatformActorId actorId,
        IReadOnlyList<TenantId> tenantIds,
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetPractitionerCalendarHandler>();
        var days = await handler.HandleAsync(new GetPractitionerCalendarQuery(tenantIds, from, to), cancellationToken).ConfigureAwait(false);

        var allSlotIds = days.SelectMany(d => d.Slots).Select(s => new SlotId(s.Id)).ToList();
        if (allSlotIds.Count == 0)
            return days;

        var bookings = scope.ServiceProvider.GetRequiredService<IBookingRepository>();

        // #6473 — this page deliberately shows every colleague's session at a collaborating studio
        // (ratified #2329, "regardless of who teaches it"), but a session where THIS actor is themselves
        // the booked participant is their student facet's business, not the teacher facet's coordination
        // view — showing it here is the role/facet leak the bug reports. Excluded by cross-referencing
        // the slot's own bookings, since Scheduling has no reference to Booking (same composition-at-the-
        // Web-layer pattern as the booked-count enrichment below).
        var allBookings = await bookings.GetBySlotIdsAsync(allSlotIds, cancellationToken).ConfigureAwait(false);
        var myClientIds = (await scope.ServiceProvider.GetRequiredService<IClientRepository>()
                .GetByLinkedActorAcrossTenantsAsync(actorId, cancellationToken)
                .ConfigureAwait(false))
            .Select(c => c.Id.Value)
            .ToHashSet();

        var myOwnBookedSlotIds = allBookings
            .Where(b => b.Status != BookingStatus.Cancelled)
            .Where(b => b.Subject.Kind == BookingSubjectKind.PlatformActor
                ? b.Subject.AsPlatformActorId() == actorId
                : myClientIds.Contains(b.Subject.AsClientId().Value))
            .Select(b => b.SlotId)
            .ToHashSet();

        days = days
            .Select(d => d with { Slots = d.Slots.Where(s => !myOwnBookedSlotIds.Contains(new SlotId(s.Id))).ToList() })
            .Where(d => d.Slots.Count > 0)
            .ToList();

        // Booked-count enrichment — Scheduling has no reference to Booking, so this composes here, same
        // pattern as DefaultActiveFeedStore's feed enrichment (#3191). Reported live (#5018): the host
        // calendar kept showing full availability after a real booking, because this field was never
        // filled in at all — not a staleness bug, a wiring gap.
        var slotIds = days.SelectMany(d => d.Slots).Where(s => s.Capacity > 0).Select(s => new SlotId(s.Id)).ToList();
        if (slotIds.Count == 0)
            return days;

        var counts = await bookings.CountConfirmedForSlotsAsync(slotIds, cancellationToken).ConfigureAwait(false);

        return days
            .Select(d => d with
            {
                Slots = d.Slots.Select(s => s with { BookedCount = counts.GetValueOrDefault(new SlotId(s.Id)) }).ToList(),
            })
            .ToList();
    }

    public async Task<IReadOnlyList<ScheduleSlotDto>> GetUnclaimedOpenSlotsAsync(
        TenantId tenantId,
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetUnclaimedOpenSlotsHandler>();
        return await handler.HandleAsync(new GetUnclaimedOpenSlotsQuery(tenantId, from, to), cancellationToken).ConfigureAwait(false);
    }

    public async Task<ScheduleSlotDto> ClaimSlotAsync(
        TenantId tenantId,
        Guid slotId,
        PlatformActorId practitionerActorId,
        CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();

        // Cross-module eligibility check — Scheduling has no reference to Practitioner's StudioCollaboration,
        // so this composition happens at the Web layer, same pattern as PractitionerScheduleClient.GetCalendarAsync's
        // callers (SpacesPage.razor/SchedulePage.razor already resolve Active TenantIds this way before calling in).
        var collaborationsHandler = scope.ServiceProvider.GetRequiredService<GetCollaborationsByActorHandler>();
        var collaborations = await collaborationsHandler
            .HandleAsync(new GetCollaborationsByActorQuery(practitionerActorId), cancellationToken)
            .ConfigureAwait(false);

        var collaboration = collaborations.FirstOrDefault(c => c.TenantId == tenantId.Value && c.Status == "Active")
            ?? throw new InvalidOperationException(DomainErrorCodes.StudioCollaboration.NotActive);

        var profileHandler = scope.ServiceProvider.GetRequiredService<GetPractitionerProfileHandler>();
        var profile = await profileHandler
            .HandleAsync(new GetPractitionerProfileQuery(new PractitionerProfileId(collaboration.ProfileId)), cancellationToken)
            .ConfigureAwait(false)
            ?? throw new InvalidOperationException(DomainErrorCodes.Practitioner.ProfileNotFound);

        var claimHandler = scope.ServiceProvider.GetRequiredService<ClaimSlotHandler>();
        return await claimHandler.HandleAsync(
            new ClaimSlotCommand(tenantId, new ScheduleSlotId(slotId), practitionerActorId, profile.DisplayName),
            cancellationToken).ConfigureAwait(false);
    }
}
