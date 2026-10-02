// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Attendance.Domain.ValueObjects;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Collaborations;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Localization;
using FlowOS.Web.Profile;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Feed;

// Discover, projected by PERSON (#2519, page-canon §6c A) up to its row shape — #2696 (owner
// ruling, live on staging 2026-07-13) reverses the ROW itself: it now leads with the practitioner's
// soonest upcoming class (studio, class title, time, fill), not a person-summary line. The
// underlying selection is still per-person (one row per practitioner, not per slot) and a
// practitioner with no upcoming class still gets a row (falls back to the original person-summary
// shape — there is no event to show, so the row cannot pretend one exists).
internal sealed class PractitionerDiscoveryFeedSource
{
    // #3069 / #2721 / ADR-0014 — NOTHING circuit-lifetime is held here. Every EF DbContext is Scoped
    // and in Blazor Server one DI scope is the CIRCUIT, so a constructor-injected handler shares its
    // context with every component on screen. This source loads while the rest of the ring loads, and
    // DefaultActiveFeedStore.SafeLoadAsync catches the collision and "degrades it to empty" — so the
    // failure is not a crash but a CALM, WRONG, BELIEVABLE cell. On the demo seed that was 12-38
    // "A second operation was started on this context instance" per load, and Discover showed nothing.
    private readonly IStringLocalizer<PublicResource> _localizer;
    private readonly IPersonAvatarClient _personAvatar;
    private readonly IServiceScopeFactory _scopeFactory;

    public PractitionerDiscoveryFeedSource(
        IStringLocalizer<PublicResource> localizer,
        IPersonAvatarClient personAvatar,
        IServiceScopeFactory scopeFactory)
    {
        _localizer = localizer;
        _personAvatar = personAvatar;
        _scopeFactory = scopeFactory;
    }

    // studioTenantId is passed ONLY by the host's «Практики» cell (#2543). When it is set, each row also
    // carries the studio's standing with that practitioner, so the dock can offer «Запросити» only where
    // the domain would accept it. The student's Discover passes none: there is no studio, and no invite.
    public async Task<IReadOnlyList<PractitionerFeedItemDto>> GetAsync(
        IReadOnlyList<string> disciplines,
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken,
        TenantId? studioTenantId = null)
    {
        // No disciplines = no discovery. The hard filter (#2500) has nothing to match on, and showing
        // everyone would be the very fallback canon forbids: a filtered feed must never quietly become
        // an unfiltered one.
        if (disciplines.Count == 0) return [];

        // ONE private scope for the whole load. The operation here is "produce this cell's rows", so
        // that is the unit that gets its own DbContexts — resolving per-query instead would open six
        // scopes for one logical read and lose the shared change-tracker between them for nothing.
        // Everything circuit-lifetime is resolved from it and never escapes it (the DTOs returned are
        // plain records, holding no tracked entity).
        await using var scope = _scopeFactory.CreateAsyncScope();
        var practitioners = scope.ServiceProvider.GetRequiredService<GetPractitionersByDisciplineHandler>();
        var practitionersByActor = scope.ServiceProvider.GetRequiredService<GetPractitionersByActorIdsHandler>();
        var slotsHandler = scope.ServiceProvider.GetRequiredService<GetPublicOpenSlotsHandler>();
        var collaborations = scope.ServiceProvider.GetRequiredService<IStudioCollaborationRepository>();
        var tenants = scope.ServiceProvider.GetRequiredService<ITenantRepository>();
        var bookings = scope.ServiceProvider.GetRequiredService<IBookingRepository>();
        var taxonomy = scope.ServiceProvider.GetRequiredService<IDisciplineTaxonomyReader>().GetAll();
        var conductedCounts = scope.ServiceProvider.GetRequiredService<GetConductedClassCountsQueryHandler>();
        var instructors = scope.ServiceProvider.GetRequiredService<IStudioInstructorRepository>();

        var byActor = new Dictionary<Guid, PractitionerProfileDto>();
        foreach (var discipline in disciplines)
        {
            var found = await practitioners
                .HandleAsync(new GetPractitionersByDisciplineQuery(discipline), cancellationToken)
                .ConfigureAwait(false);

            // A practitioner who teaches two of your practices is still one person, not two rows.
            foreach (var profile in found)
                byActor.TryAdd(profile.ActorId, profile);
        }

        // Their upcoming classes, already discipline-filtered by the same rule the feed applies (#2500),
        // so a Yoga teacher's Capoeira class does not count toward what they have *for you*.
        var slots = await slotsHandler
            .HandleAsync(new GetPublicOpenSlotsQuery(from, to, disciplines), cancellationToken)
            .ConfigureAwait(false);

        // #3966 — the CLASS's own discipline tag is authoritative here, the same as the storefront and
        // the booking path; a teacher's declared specialities are not a second gate on top of it. `slots`
        // above already passed GetPublicOpenSlotsHandler's discipline filter, so any instructor teaching
        // one of them belongs in Discover even when their profile has not declared that discipline (a
        // cover class, a new offering) — fetch the ones the declared-discipline pass above missed.
        var undeclaredInstructorIds = slots
            .SelectMany(TeacherActorIds)
            .Where(id => !byActor.ContainsKey(id))
            .Select(id => new PlatformActorId(id))
            .Distinct()
            .ToList();

        if (undeclaredInstructorIds.Count > 0)
        {
            var undeclared = await practitionersByActor
                .HandleAsync(new GetPractitionersByActorIdsQuery(undeclaredInstructorIds), cancellationToken)
                .ConfigureAwait(false);

            foreach (var profile in undeclared)
                byActor.TryAdd(profile.ActorId, profile);
        }

        if (byActor.Count == 0) return [];

        // One read for the whole cell, not one per row: the studio's standing with every practitioner it
        // has ever engaged. A row with no entry has no standing — and that is exactly the invitable case.
        // #6420 — carries InitiatedBy/PausedBy/InvitedAt alongside Status: the dock's keys are gated on
        // WHO initiated/paused, not only on the status word (DetailSheet/spec.md's PractitionerDetail row,
        // "keys = the guards") — without these, a key could be offered that StudioCollaboration itself
        // would refuse (the #2520 shape).
        var standing = new Dictionary<Guid, StandingInfo>();
        if (studioTenantId is { } tenant)
        {
            foreach (var c in await collaborations.GetByTenantAsync(tenant, 0, int.MaxValue, cancellationToken).ConfigureAwait(false))
                standing[c.PractitionerActorId.Value] = new StandingInfo(c.Id.Value, c.Status.ToString(), c.InitiatedBy, c.PausedBy, c.InvitedAt);
        }

        // #2681 — the row IS a person, so its face comes from the person, not from the practitioner
        // profile the row was built from. One call for the whole cell, not one per row.
        // The tally costs N sequential round trips (EF cannot translate the batch form — see
        // CountConductedBySubjectsAsync). N round trips on the CIRCUIT's shared context is precisely the
        // window #2453 crashes in, which is why this whole method now runs in its own scope.
        //
        // Absent from the dictionary means "has taught none through this platform", which the hero
        // renders as SILENCE rather than as a zero (#2818).
        var conducted = await conductedCounts
            .HandleAsync(
                new GetConductedClassCountsQuery(
                    [.. byActor.Keys.Select(id => TrustSubjectRef.From(new PlatformActorId(id)))]),
                cancellationToken)
            .ConfigureAwait(false);

        var faces = await _personAvatar
            .GetManyAsync([.. byActor.Keys.Select(id => new PlatformActorId(id))], cancellationToken)
            .ConfigureAwait(false);

        // #6676/#6678 — a class is its roster instructor's and its practitioner owner's (DEC-094 rule 1/6).
        // A venue-less slot has no tenant to resolve a studio name or count tenant-scoped bookings against
        // and no roster instructor; a hoteling slot whose owner has no roster entry has none either. Both
        // stay in this feed, found by ownership; a venue-less one is named «Без студії» and counted
        // tenant-free below.
        var eligible = slots
            .Where(s => TeacherActorIds(s).Any(byActor.ContainsKey))
            .ToList();

        // #6316 — "where they teach", the same roster linkage the feed ROW's own sub-line already
        // reads (FollowedPeopleFeedSource, Feed.Practitioner.NowTeachesAt) — DEC-032 opt-in consent,
        // not a fresh StudioCollaboration read. Discover's row never consulted this before; the sheet
        // needed it, and the row's own claim ("Тепер веде в …") is the reason to reuse this exact data
        // rather than a second, parallel "active collaboration" concept.
        var linkedInstructors = await instructors
            .GetByLinkedActorIdsAsync([.. byActor.Keys.Select(id => new PlatformActorId(id))], cancellationToken)
            .ConfigureAwait(false);
        var linkedTenantsByActor = linkedInstructors
            .Where(i => i.LinkedActorId.HasValue)
            .GroupBy(i => i.LinkedActorId!.Value.Value)
            .ToDictionary(g => g.Key, g => g.Select(i => i.TenantId.Value).Distinct().ToList());

        // #2696 — the row now leads with the soonest class's studio + fill, so both need resolving
        // here rather than in FlowCard: TenantId alone (already on PublicSlotDto) isn't a display
        // name, and the confirmed-booking count isn't projected by GetPublicOpenSlotsHandler at all
        // (only the slot's total Capacity is). One tenant lookup per distinct studio, not per slot —
        // #6316 extends the distinct set to the roster-linked tenants above too, so a practitioner who
        // teaches at a studio with no class in THIS window still resolves a name/slug for the sheet's
        // "where they teach" list.
        var studioNames = new Dictionary<Guid, string>();
        var studioSlugs = new Dictionary<Guid, string>();
        var studioLogos = new Dictionary<Guid, string?>();
        foreach (var tenantId in eligible.Where(s => s.TenantId.HasValue).Select(s => s.TenantId!.Value)
            .Concat(linkedTenantsByActor.Values.SelectMany(t => t))
            .Distinct())
        {
            var t = await tenants.FindAsync(new TenantId(tenantId), cancellationToken).ConfigureAwait(false);
            if (t is null) continue;
            studioNames[tenantId] = t.Name;
            studioSlugs[tenantId] = t.Slug;
            studioLogos[tenantId] = t.LogoRef;
        }

        var upcoming = new Dictionary<Guid, List<PractitionerClassDto>>();
        // #6420 — the relationship region's "classes at this studio" needs a subset of the same
        // classes, scoped to studioTenantId, kept separate from the unscoped Classes list rendered
        // lower on the sheet (PractitionerDetail/spec.md → "Relationship"). Built in the same loop
        // rather than a second pass, so the booked-count read (below) is not doubled.
        var studioUpcoming = new Dictionary<Guid, List<PractitionerClassDto>>();
        // #6676 — one tenant-free batch for every venue-less slot; the per-slot tenant-scoped count
        // below cannot be asked without a TenantId.
        var venuelessBooked = await bookings
            .CountConfirmedForSlotsAsync(
                [.. eligible.Where(s => s.TenantId is null).Select(s => new Modules.Booking.Domain.ValueObjects.SlotId(s.SlotId))],
                cancellationToken)
            .ConfigureAwait(false);
        foreach (var s in eligible.OrderBy(s => s.StartUtc))
        {
            var booked = s.TenantId is { } slotTenant
                ? await bookings
                    .CountConfirmedForSlotAsync(new TenantId(slotTenant), new Modules.Booking.Domain.ValueObjects.SlotId(s.SlotId), cancellationToken)
                    .ConfigureAwait(false)
                : venuelessBooked.GetValueOrDefault(new Modules.Booking.Domain.ValueObjects.SlotId(s.SlotId));
            var studioName = s.TenantId is { } nameTenant
                ? studioNames.GetValueOrDefault(nameTenant, "")
                : _localizer["Practitioner.NoStudio"].Value;
            var dto = new PractitionerClassDto(
                s.SlotId, s.Title, s.StartUtc, s.EndUtc,
                studioName, s.Capacity, booked);

            foreach (var teacher in TeacherActorIds(s).Where(byActor.ContainsKey))
            {
                var list = upcoming.TryGetValue(teacher, out var existing) ? existing : upcoming[teacher] = [];
                list.Add(dto);

                if (studioTenantId is { } ownTenant && s.TenantId == ownTenant.Value)
                {
                    var studioList = studioUpcoming.TryGetValue(teacher, out var studioExisting)
                        ? studioExisting
                        : studioUpcoming[teacher] = [];
                    studioList.Add(dto);
                }
            }
        }

        return byActor.Values
            .Select(p =>
            {
                // The detail sheet carries the classes rather than fetching them: the family's own law
                // (SpaceDetail, StudentDetail) is that the item is fully known from the already-loaded
                // row. It is also the ADR-0014 hazard avoided by construction — a component that queries
                // on its own races the page it opened over the circuit's single scoped DbContext (#2453).
                var has = upcoming.TryGetValue(p.ActorId, out var classes);
                // #2696: a practitioner WITH an upcoming class shows that class on the row (studio,
                // title, time, fill) — the sub-line/person-summary is gone from this case entirely.
                // «Поки без занять» remains for the one case it was always honest about: there is no
                // event to show, so the row cannot pretend one exists — it falls back to the person
                // summary (#2519's original reasoning still holds for exactly this state).
                var subLine = has ? null : _localizer["Feed.Practitioner.NoClasses"].Value;

                // Absent OR zero collapses to null here rather than in the view: one place decides
                // what "nothing to say" means, so a second surface reusing this DTO cannot accidentally
                // render «0».
                var conductedCount = conducted.TryGetValue(
                    TrustSubjectRef.From(new PlatformActorId(p.ActorId)), out var cc) && cc > 0
                    ? cc
                    : (int?)null;

                // #6316 — the sheet's "where they teach" list, resolved from the same roster linkage
                // as the row's own sub-line (above), never a fetch of its own.
                var studios = linkedTenantsByActor.TryGetValue(p.ActorId, out var tenantIds)
                    ? tenantIds
                        .Where(studioNames.ContainsKey)
                        .Select(id => new PractitionerStudioDto(id, studioNames[id], studioSlugs.GetValueOrDefault(id, ""), studioLogos.GetValueOrDefault(id)))
                        .ToList()
                    : (IReadOnlyList<PractitionerStudioDto>)[];

                // #6420 — the row's own status marker (IEventFeedItem.StatusSuffix) and the detail
                // sheet's relationship region both render this SAME localized word — resolved upstream,
                // here, per that slot's own law, never inside the component.
                var standingInfo = standing.GetValueOrDefault(p.ActorId);
                var standingLabel = standingInfo is null ? null : _localizer[$"Feed.Practitioner.Standing.{standingInfo.Status}"].Value;
                var studioClasses = studioUpcoming.TryGetValue(p.ActorId, out var sc) ? sc : (IReadOnlyList<PractitionerClassDto>)[];

                return new PractitionerFeedItemDto(
                    p.ActorId,
                    p.DisplayName,
                    faces.GetValueOrDefault(p.ActorId),
                    [.. p.Disciplines.Select(d => DisciplineDisplayName.Resolve(d.Name, taxonomy))],
                    p.Disciplines.FirstOrDefault()?.Element,
                    p.Location,
                    has ? classes! : [],
                    p.CreatedAtUtc,
                    subLine,
                    ProfileId: p.Id,
                    CollaborationStatus: standingInfo?.Status,
                    ConductedClasses: conductedCount,
                    PracticeSinceYear: p.PracticeSinceYear,
                    Slug: p.Slug,
                    Bio: p.Bio,
                    SocialLinks: p.SocialLinks,
                    GalleryRefs: p.GalleryRefs,
                    DefaultGalleryRef: p.DefaultGalleryRef,
                    Studios: studios,
                    CollaborationId: standingInfo?.CollaborationId,
                    CollaborationInitiatedBy: standingInfo?.InitiatedBy ?? CollaborationPartyRole.Unknown,
                    CollaborationPausedBy: standingInfo?.PausedBy ?? CollaborationPartyRole.Unknown,
                    CollaborationInvitedAt: standingInfo?.InvitedAt,
                    StandingLabel: standingLabel,
                    StudioClasses: studioClasses,
                    DisciplineElements: [.. p.Disciplines.Select(d => (string?)d.Element)]);
            })
            .ToList();
    }

    // #6676/#6678 — whose class a slot is: its roster instructor and/or its practitioner owner. Distinct, so
    // one person who is both never gets the class twice.
    private static IEnumerable<Guid> TeacherActorIds(PublicSlotDto s)
    {
        if (s.InstructorActorId is { } instructor) yield return instructor;
        if (s.OwnerActorId is { } owner && owner != s.InstructorActorId) yield return owner;
    }

    // #6420 — one round trip's worth of the studio's own standing with a practitioner, extracted from
    // the aggregate into a plain record so nothing downstream holds a reference into the disposed scope's
    // DbContext. See DetailSheet/spec.md's PractitionerDetail row for what each field gates.
    private sealed record StandingInfo(
        Guid CollaborationId,
        string Status,
        CollaborationPartyRole InitiatedBy,
        CollaborationPartyRole PausedBy,
        DateTimeOffset InvitedAt);
}

// A practitioner as a feed row. It implements IEventFeedItem because that is what FlowCard consumes,
// but almost none of the event fields apply — a person has no capacity, no booking and no studio. The
// ones that do carry the card's person-focus (#1987): the name is the essence line, the disciplines the
// eyebrow, the city the location.
public sealed record PractitionerFeedItemDto(
    Guid ActorId,
    string DisplayName,
    string? AvatarRef,
    IReadOnlyList<string> Disciplines,
    string? Element,
    string? City,
    IReadOnlyList<PractitionerClassDto> Classes,
    DateTimeOffset ProfileCreatedUtc,
    // #2696 — null when there's an upcoming class (the row shows the class itself, no sub-line);
    // set only for the no-upcoming-class fallback («Поки без занять»).
    string? SubLine,
    // #2543 — the practitioner's PROFILE id and the studio's standing with them. Both are null in the
    // student's Discover, which has no studio and no invite to offer; the host's «Практики» cell fills
    // them so the dock can show what the DOMAIN allows rather than a key that would be refused.
    Guid? ProfileId = null,
    string? CollaborationStatus = null,
    // #2818 — sealed occurrences this person taught or hosted, cross-tenant (#1753). NULL, not 0, when
    // they have taught none through the platform: a teacher who has not taught HERE is not a teacher
    // who has taught NONE, and the hero renders null as silence rather than as a number.
    int? ConductedClasses = null,
    // #2818 — the OWNER-DECLARED year they began practising (not derived from platform tenure). NULL when
    // undeclared; the hero renders «N років практики» from it and omits when null.
    int? PracticeSinceYear = null,
    // #6316 — the sheet's content section (spec.md → "Content below the hero"), threaded onto the row
    // exactly like Classes: the family's law is that the detail sheet does not fetch, so everything it
    // renders beyond the hero arrives here, read straight off the already-loaded PractitionerProfileDto.
    string Slug = "",
    string? Bio = null,
    IReadOnlyList<SocialLinkDto>? SocialLinks = null,
    IReadOnlyList<string>? GalleryRefs = null,
    string? DefaultGalleryRef = null,
    IReadOnlyList<PractitionerStudioDto>? Studios = null,
    // #6420 — the studio's own standing, beyond the status word: the collaboration's id (Withdraw/
    // Pause/Resume/End all act on it) and who initiated/paused it, which the family's "keys = the
    // guards" law needs to gate Відкликати/Відновити correctly (StudioCollaboration.Withdraw/Resume
    // refuse a caller who is not the initiator/pausing party). Unknown, not null, when there is no
    // collaboration at all or the fact predates #5544 — matching the domain's own default. StandingLabel
    // is the ONE localized word both the row's StatusSuffix and the detail's relationship region render.
    Guid? CollaborationId = null,
    CollaborationPartyRole CollaborationInitiatedBy = CollaborationPartyRole.Unknown,
    CollaborationPartyRole CollaborationPausedBy = CollaborationPartyRole.Unknown,
    DateTimeOffset? CollaborationInvitedAt = null,
    string? StandingLabel = null,
    // #6420 — this practitioner's upcoming classes AT THIS STUDIO ONLY, a subset of Classes (which is
    // cross-studio, #6316) — the relationship region renders this, never the unscoped list. Empty on
    // the student's Discover, which has no studio to scope to.
    IReadOnlyList<PractitionerClassDto>? StudioClasses = null,
    // #6839 — the element each entry of Disciplines is bound to, index-for-index (Disciplines[i] ↔
    // DisciplineElements[i]); the hero colours each word by it. Shorter than Disciplines (or null) means the
    // tail is unbound and takes the neutral ink.
    IReadOnlyList<string?>? DisciplineElements = null) : IEventFeedItem
{
    public IReadOnlyList<string?> DisciplineElements { get; init; } = DisciplineElements ?? [];
    // Records constructed with `[]`/null collection literals still need a non-null instance the view
    // can enumerate without a null-check at every call site — same posture as Classes/Disciplines above.
    public IReadOnlyList<string> GalleryRefs { get; init; } = GalleryRefs ?? [];
    public IReadOnlyList<PractitionerStudioDto> Studios { get; init; } = Studios ?? [];
    public IReadOnlyList<PractitionerClassDto> StudioClasses { get; init; } = StudioClasses ?? [];

    public bool HasUpcoming => Classes.Count > 0;

    // A live standing is one a fresh invite would duplicate — the domain refuses exactly these
    // (practitioner.collaboration_already_exists). Declined/Withdrawn/Ended are finished history, and
    // asking again after a refusal is a legitimate move, not a duplicate.
    public bool AlreadyEngaged =>
        CollaborationStatus is "Invited" or "Active" or "Paused";

    public DateTimeOffset? NextClassUtc => Classes.Count > 0 ? Classes[0].StartUtc : null;

    Guid IFeedItem.Id => ActorId;

    // FlowCard puts InstructorName on the essence line and Title on the sub-line below it, so Title
    // carries what this person has for you — not their name again. Search still finds them by name:
    // FeedPage's predicate covers InstructorName and StudioName (the disciplines) as well as Title.
    // #2696 — with an upcoming class, the row's essence line IS the class title (InstructorName
    // below is null for exactly this case, so FlowCard's own teacher-or-title fallback picks it up).
    // With none, Title falls back to the person-summary sub-line («Поки без занять») as before.
    string IFeedItem.Title => HasUpcoming ? Classes[0].Title : (SubLine ?? "");

    // The row's own presentation time is the next class. A practitioner with none has NO time — and
    // says so rather than inventing one (#2512): HasTime is false and the card prints no clock. The
    // ordering never leans on this value for the unscheduled (they are grouped after everyone with a
    // class), so ProfileCreatedUtc is a real instant, not a sentinel standing in for "never".
    DateTimeOffset IFeedItem.FeedTime => NextClassUtc ?? ProfileCreatedUtc;
    bool IFeedItem.HasTime => NextClassUtc.HasValue;

    string? IFeedItem.AccentElement => Element;
    FeedItemKind IFeedItem.Kind => FeedItemKind.Schedule;

    DateTimeOffset IEventFeedItem.StartUtc => NextClassUtc ?? ProfileCreatedUtc;
    DateTimeOffset IEventFeedItem.EndUtc => NextClassUtc ?? ProfileCreatedUtc;
    // Null exactly when there's an upcoming class — FlowCard's essence line falls back to Title
    // (the class name) instead of the teacher's name (#2696: the row is now the event, not the
    // person). With no class, the teacher's name IS the essence, same as before #2696.
    string? IEventFeedItem.InstructorName => HasUpcoming ? null : DisplayName;
    string? IEventFeedItem.InstructorPhotoUrl => AvatarRef;
    // #5318 — NOT bounded here (Zenbook's review on PR #5324). `.fc-studio` already carries
    // `white-space: nowrap; overflow: hidden; text-overflow: ellipsis`, so this can never render as a
    // wall of text — confirmed against the owner's own screenshot, which shows a clean ellipsis
    // ("Сучасний та…"), not a wrap. This value also feeds FeedPage's search predicate
    // (`i.StudioName.Contains(_query, ...)`), so truncating it here would have silently broken search
    // for a discipline past position 10 on a grandfathered profile. The actual bug is in
    // PractitionerDetail.razor's `.prd-hero-ctx`, which has no such guard.
    string IEventFeedItem.StudioName => HasUpcoming ? Classes[0].StudioName : string.Join(" · ", Disciplines);
    string? IEventFeedItem.Location => City;
    int IEventFeedItem.CapacityTotal => HasUpcoming ? Classes[0].CapacityTotal : 0;
    int? IEventFeedItem.CapacityBooked => HasUpcoming ? Classes[0].CapacityBooked : null;
    Guid? IEventFeedItem.BookingId => null;

    // #6420 — the row's status-axis slot (component-canon, FlowCard's fc-status-label, #6108): the
    // studio's own standing with this practitioner, the one fact the host cell exists to surface.
    // Absent (null) when there is no collaboration — including always, on the student's Discover,
    // which never populates StandingLabel. The word itself is resolved upstream in
    // PractitionerDiscoveryFeedSource, per this slot's own law — never here.
    string? IEventFeedItem.StatusSuffix => StandingLabel;
}

// One of the practitioner's upcoming classes, carried on the row so the detail needs no query of its
// own. StudioName/CapacityTotal/CapacityBooked (#2696) are resolved once per discovery cell in
// PractitionerDiscoveryFeedSource — GetPublicOpenSlotsHandler projects only a TenantId (not a display
// name) and no booking count at all.
public sealed record PractitionerClassDto(
    Guid SlotId,
    string Title,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    string StudioName,
    int CapacityTotal,
    int CapacityBooked);

// A studio the practitioner currently teaches at (roster linkage, DEC-032), carried on the row for the
// sheet's "where they teach" list (#6316) — the same data the row's own sub-line already reads
// (Feed.Practitioner.NowTeachesAt), never a second query. LogoRef (#6337) is an opaque media key off
// the same Tenant load, never a URL.
public sealed record PractitionerStudioDto(Guid TenantId, string Name, string Slug, string? LogoRef = null);
