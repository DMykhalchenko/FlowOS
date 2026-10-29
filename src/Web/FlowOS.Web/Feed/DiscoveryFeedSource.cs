// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Collaborations;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Profile;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Feed;

internal sealed class DiscoveryFeedSource
{
    // #3586 / #2721 / ADR-0014 — NOTHING circuit-lifetime is held here. The Discover cell resolves this
    // source straight off the circuit, so its handler and repository reads would race the page's own
    // queries on the one Scoped DbContext — the shape that produced #3396, and SafeLoadAsync degrades
    // Discover to an empty cell rather than an error anyone can see. The followed-teacher /
    // followed-studio / tracked-actor legs were already safe: they resolve this source from their own
    // child scope (#3200), and that keeps working — a source resolved from a fresh scope simply opens
    // a fresh one of its own. IPersonAvatarClient stays constructor-injected: it resolves its own child
    // scope per operation (#2666).
    private readonly IPersonAvatarClient _personAvatar;
    private readonly IServiceScopeFactory _scopeFactory;

    public DiscoveryFeedSource(
        IPersonAvatarClient personAvatar,
        IServiceScopeFactory scopeFactory)
    {
        _personAvatar = personAvatar;
        _scopeFactory = scopeFactory;
    }

    // disciplineFilter is passed ONLY by the Discover cell (page-canon §6c A). The followed-teacher /
    // followed-studio / tracked-actor cells reuse this source and deliberately pass none: those are
    // explicit subscriptions, and filtering out someone you chose to follow would be the system
    // overruling a decision the human already made.
    public async Task<IReadOnlyList<DiscoverySlotFeedItemDto>> GetAsync(
        DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken,
        IReadOnlySet<Guid>? instructorFilter = null,
        IReadOnlySet<Guid>? studioFilter = null,
        IReadOnlyList<string>? disciplineFilter = null,
        // DEC-131 — the guest-instructor marker (DEC-105/DEC-110) presumes the viewer is the studio's
        // OUTSIDE audience. A caller whose viewer operates the row's own tenant (the followed-studio and
        // tracked-actor legs, #5839; first wired for the workspace upcoming widget, #5740, removed in
        // #6368) passes its own TenantId claim here so that tenant's rows never render "· гість" for
        // their own operator — DiscoveryFeedSource's other callers pass none and are unaffected.
        TenantId? viewerTenantId = null)
    {
        // ONE private scope for the whole load (unit-of-work granularity, ADR-0014): the slot read and
        // the tenant / hall / profile hydration below are one logical cell build.
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<GetPublicOpenSlotsHandler>();

        var slots = await handler
            .HandleAsync(new GetPublicOpenSlotsQuery(from, to, disciplineFilter), cancellationToken)
            .ConfigureAwait(false);

        // «Мої вчителі» (#2061b1) / «Мої студії» (#2061b2) reuse this source scoped to followed teachers/studios.
        if (instructorFilter is not null)
            slots = [.. slots.Where(s => s.InstructorActorId is { } aid && instructorFilter.Contains(aid))];
        // #4952 — a venue-less slot has no tenant, so it can never match a studio filter.
        if (studioFilter is not null)
            slots = [.. slots.Where(s => s.TenantId is { } stid && studioFilter.Contains(stid))];

        if (slots.Count == 0) return [];

        var tenants = scope.ServiceProvider.GetRequiredService<ITenantRepository>();
        var halls = scope.ServiceProvider.GetRequiredService<IHallRepository>();
        var profiles = scope.ServiceProvider.GetRequiredService<GetOwnPractitionerProfileHandler>();
        var collaborations = scope.ServiceProvider.GetRequiredService<GetCollaborationsByActorHandler>();
        var taxonomy = scope.ServiceProvider.GetRequiredService<IDisciplineTaxonomyReader>();

        // #4952 — a venue-less slot has no tenant/studio to resolve.
        var tenantInfo = new Dictionary<Guid, (string Name, string Slug, string? City, string? LogoRef)>();
        foreach (var tenantId in slots.Where(s => s.TenantId.HasValue).Select(s => s.TenantId!.Value).Distinct())
        {
            var tenant = await tenants.FindAsync(new TenantId(tenantId), cancellationToken).ConfigureAwait(false);
            if (tenant is not null)
                tenantInfo[tenantId] = (tenant.Name, tenant.Slug, tenant.AddressLocality, tenant.LogoRef);
        }

        // #2530 — where the class happens. Location was hardcoded null here, so every discovered class
        // happened NOWHERE — and in a feed of studios you have never visited, the place is half the
        // decision.
        var hallNames = new Dictionary<Guid, string>();
        foreach (var tenantId in slots.Where(s => s.HallId.HasValue && s.TenantId.HasValue).Select(s => s.TenantId!.Value).Distinct())
        {
            foreach (var hall in await halls.GetByTenantAsync(new TenantId(tenantId), cancellationToken).ConfigureAwait(false))
                hallNames[hall.Id.Value] = hall.Name;
        }

        // The Discover feed-item focuses the teacher: resolve each linked practitioner's primary
        // discipline element (aura) + avatar (#1987). Deduped by actor — many slots share a teacher.
        // Web-layer join, mirroring NewStudentsFeedSource; Scheduling stays clean and only yields the id.
        //
        // #2681 — the face is the PERSON'S, not the practitioner profile's, and it is resolved for the whole
        // cell in ONE call. Practitioner does not (and must not) reference Platform, so this join belongs
        // here in the composition root.
        var teacherActorIds = slots
            .Where(s => s.InstructorActorId.HasValue)
            .Select(s => new PlatformActorId(s.InstructorActorId!.Value))
            .Distinct()
            .ToList();

        var faces = await _personAvatar.GetManyAsync(teacherActorIds, cancellationToken).ConfigureAwait(false);

        var teacherInfo = new Dictionary<Guid, (string? Element, string? AvatarRef)>();
        // #4936 / DEC-105 — "guest at THAT tenant" is per (actor, tenant), not per actor: a
        // practitioner can be a resident of one studio and a guest at another, so the set is keyed
        // on the pair rather than collapsed to "has any active collaboration anywhere".
        var activeCollaborationTenants = new Dictionary<Guid, HashSet<Guid>>();
        foreach (var actorId in teacherActorIds)
        {
            var profile = await profiles
                .HandleAsync(new GetOwnPractitionerProfileQuery(actorId), cancellationToken)
                .ConfigureAwait(false);
            var primary = profile?.Disciplines.Count > 0 ? profile.Disciplines[0] : null;
            teacherInfo[actorId.Value] = (primary?.Element, faces.GetValueOrDefault(actorId.Value));

            var actorCollaborations = await collaborations
                .HandleAsync(new GetCollaborationsByActorQuery(actorId), cancellationToken)
                .ConfigureAwait(false);
            activeCollaborationTenants[actorId.Value] = actorCollaborations
                .Where(c => c.Status == nameof(CollaborationStatus.Active))
                .Select(c => c.TenantId)
                .ToHashSet();
        }

        return slots
            .Select(s =>
            {
                var (name, slug, city, logoRef) = s.TenantId is { } dtid
                    ? tenantInfo.GetValueOrDefault(dtid, (string.Empty, string.Empty, (string?)null, (string?)null))
                    : (string.Empty, string.Empty, (string?)null, (string?)null);
                var (instructorElement, avatarRef) = s.InstructorActorId is { } aid
                    ? teacherInfo.GetValueOrDefault(aid)
                    : default;
                // #6139 — the row's OWN accent is the class's discipline, not the teacher's aura above:
                // the two are different subjects (component-canon §6/§7) and this source used to conflate
                // them by feeding the teacher's element straight into AccentElement.
                var accentElement = s.Discipline is { Length: > 0 } d && taxonomy.TryGetElement(d, out var el)
                    ? el
                    : null;
                var isGuest = s.InstructorActorId is { } gaid && s.TenantId is { } gtid
                    && activeCollaborationTenants.TryGetValue(gaid, out var tenantSet)
                    && tenantSet.Contains(gtid)
                    && gtid != viewerTenantId?.Value;
                return new DiscoverySlotFeedItemDto(
                    s.SlotId,
                    s.Title,
                    s.StartUtc,
                    s.EndUtc,
                    name,
                    slug,
                    s.InstructorDisplayName,
                    s.Capacity,
                    accentElement,
                    instructorElement,
                    avatarRef,
                    FeedSlotMapper.Place(s.HallId, hallNames, city, s.Format == nameof(FlowOS.BuildingBlocks.Domain.Online.ClassFormat.Online)),
                    isGuest,
                    InstructorActorId: s.InstructorActorId,
                    IsIndividual: s.EventType == nameof(FlowOS.Modules.Scheduling.Domain.Entities.ScheduleEventType.Individual),
                    StudioLogoRef: logoRef);
            })
            .ToList();
    }
}

public sealed record DiscoverySlotFeedItemDto(
    Guid SlotId,
    string Title,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    string StudioName,
    string StudioSlug,
    string? InstructorDisplayName,
    int CapacityTotal,
    // #6139 — the CLASS's own discipline element (component-canon §6): the row's accent. Was previously
    // absent from this DTO entirely — InstructorElement below fed AccentElement instead, conflating the
    // two subjects the canon keeps separate.
    string? AccentElementSlug,
    // The teacher's accumulated-discipline aura (component-canon §7 / avatar-nebula-ring.md): hue ← the
    // person's disciplines, never the event's. Feeds FlowAvatar's own core avatar, not the row accent.
    string? InstructorElement,
    string? InstructorAvatarRef,
    string? Place = null,
    bool IsGuest = false,
    // #5794 — was batch-filled by the workspace upcoming widget's source, removed with the widget in
    // #6368; no caller fills it now, so FlowCard falls back to the total-only "N місць" reading. Kept
    // because IEventFeedItem carries the member for every row kind.
    int? CapacityBooked = null,
    // #6351 — who teaches the slot. Added for the workspace upcoming widget's one-row-per-teacher rule
    // (widget removed in #6368). Null when the slot names no instructor.
    Guid? InstructorActorId = null,
    // #6767 — see IEventFeedItem.IsIndividual.
    bool IsIndividual = false,
    // #6833 — see IEventFeedItem.SeriesMore.
    int SeriesMore = 0,
    // #6962 — see IEventFeedItem.CalendarSource.
    CalendarEventSource CalendarSource = CalendarEventSource.Own,
    // 22m / DEC-377 — see IEventFeedItem.CalendarRole: stamped CalendarEventRole.Following for the calendar's «Стежу»; null everywhere else.
    CalendarEventRole? Role = null,
    // The studio's own mark (Tenant.LogoRef, an opaque media key): «Обране» draws it on the space's row. Not part of IEventFeedItem — the class row's face is the teacher's (#5699).
    string? StudioLogoRef = null) : IEventFeedItem
{
    Guid IFeedItem.Id => SlotId;
    DateTimeOffset IFeedItem.FeedTime => StartUtc;
    string? IFeedItem.AccentElement => AccentElementSlug;
    string? IFeedItem.InstructorElement => InstructorElement;
    FeedItemKind IFeedItem.Kind => FeedItemKind.Schedule;
    // #5597 / canon §6c — the subject is a CLASS: a real interval that starts and ends, so "has it
    // happened yet" is a question this row has and the past-mark answers.
    bool IEventFeedItem.SubjectIsEventInTime => true;
    string? IEventFeedItem.InstructorName => InstructorDisplayName;
    CalendarEventRole? IEventFeedItem.CalendarRole => Role;
    // Raw avatar ref (like NewStudentFeedItem); FlowCard builds the /media/{ref} URL.
    string? IEventFeedItem.InstructorPhotoUrl => InstructorAvatarRef;
    string? IEventFeedItem.Location => Place;
    int? IEventFeedItem.CapacityBooked => CapacityBooked;
    Guid? IEventFeedItem.BookingId => null;
    // #4936 / DEC-105 — see IEventFeedItem.IsGuestInstructor.
    bool IEventFeedItem.IsGuestInstructor => IsGuest;
}
