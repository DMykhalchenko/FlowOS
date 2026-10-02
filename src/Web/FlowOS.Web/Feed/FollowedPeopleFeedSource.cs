// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Localization;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Profile;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Feed;

// #2820 (owner ruling — person-first Обране) — the followed-people leg of Favorites projects the PEOPLE
// you follow as PERSON rows (PractitionerFeedItemDto), NOT their slots. The old FollowedTeachersFeedSource
// showed only a followed actor's upcoming class SLOTS, so following a teacher with zero upcoming classes
// produced nothing and the follow felt broken (#2820). This mirrors PractitionerDiscoveryFeedSource's
// row shape (page-canon §6c A: rows are people; a person with an upcoming class leads with it, one with
// none falls back to «Поки без занять») — but selects by the FOLLOWED-ACTOR set instead of by discipline,
// and does NOT discipline-filter their classes (you follow the PERSON, so you want all their public
// classes). Followed studios keep their own slot leg (FollowedStudiosFeedSource) — the two are merged by
// the caller.
//
// #2867 — ADR-0014 scope isolation. This source runs on a Blazor circuit while the components around it
// (the feed's other cells, the header bell) load. It USED to constructor-inject circuit-scoped repos and
// handlers, so its GetFollowedActorsAsync raced the circuit's shared RelationshipsDbContext, threw "A
// second operation was started on this context instance", and SafeLoadAsync swallowed it: «Обране»
// silently went empty — reintroducing the exact symptom #2820 fixed. The earlier "sequential awaits are
// safe" note was wrong: the hazard is not concurrency WITHIN this method (its awaits are sequential), it
// is ANOTHER circuit component touching the SAME DbContext at the same time. Fix (like StudioSettingsClient):
// resolve every DbContext-touching dependency from ONE fresh child scope per call, so this source never
// shares the circuit's DbContext. Its own awaits stay sequential, so the single child-scope DbContext is
// safe. IStringLocalizer holds no DbContext and stays injected directly.
internal sealed class FollowedPeopleFeedSource
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IStringLocalizer<PublicResource> _localizer;

    public FollowedPeopleFeedSource(
        IServiceScopeFactory scopeFactory,
        IStringLocalizer<PublicResource> localizer)
    {
        _scopeFactory = scopeFactory;
        _localizer = localizer;
    }

    public async Task<IReadOnlyList<PractitionerFeedItemDto>> GetAsync(
        PlatformActorId followerId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        // One fresh child scope for the whole cell load: every dependency below hangs off a scoped
        // DbContext, and resolving them here gives this source its OWN DbContext instances instead of the
        // circuit's shared ones (ADR-0014, #2867). The awaits stay sequential, so this single scope is safe.
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var edges = sp.GetRequiredService<IEdgeRepository>();
        var practitioners = sp.GetRequiredService<IPractitionerClient>();
        var slotsHandler = sp.GetRequiredService<GetPublicOpenSlotsHandler>();
        var tenants = sp.GetRequiredService<ITenantRepository>();
        var bookings = sp.GetRequiredService<IBookingRepository>();
        var personAvatar = sp.GetRequiredService<IPersonAvatarClient>();
        var taxonomy = sp.GetRequiredService<IDisciplineTaxonomyReader>().GetAll();
        var instructors = sp.GetRequiredService<IStudioInstructorRepository>();

        var followed = await edges.GetFollowedActorsAsync(followerId, cancellationToken).ConfigureAwait(false);
        if (followed.Count == 0) return [];

        // Resolve each followed actor's practitioner profile. A followed actor with no practitioner
        // profile (you followed someone who does not teach) simply produces no person card — there is no
        // profile to show.
        var byActor = new Dictionary<Guid, Modules.Practitioner.Application.Queries.PractitionerProfileDto>();
        foreach (var actor in followed)
        {
            var profile = await practitioners.GetOwnProfileAsync(actor, cancellationToken).ConfigureAwait(false);
            if (profile is not null)
                byActor.TryAdd(profile.ActorId, profile);
        }

        if (byActor.Count == 0) return [];

        // Their upcoming public classes — NOT discipline-filtered (you follow the person, so all their
        // public classes count), then narrowed to the followed set.
        var slots = await slotsHandler
            .HandleAsync(new GetPublicOpenSlotsQuery(from, to, null), cancellationToken)
            .ConfigureAwait(false);

        // #4952 — a venue-less slot has no tenant to resolve a studio name or count bookings against
        // (both below are tenant-scoped); it drops out of this feed rather than fail those lookups.
        var eligible = slots
            .Where(s => s.InstructorActorId.HasValue && byActor.ContainsKey(s.InstructorActorId.Value) && s.TenantId.HasValue)
            .ToList();

        // Face comes from the PERSON, one call for the whole cell (#2681).
        var faces = await personAvatar
            .GetManyAsync([.. byActor.Keys.Select(id => new PlatformActorId(id))], cancellationToken)
            .ConfigureAwait(false);

        // #4905 — a followed practitioner who just accepted a studio collaboration (DEC-032 consent,
        // StudioInstructor.LinkActor) has nowhere else this fact surfaces: the roster link is silent by
        // design (no notification, per #4851's honest limits), and a freshly-accepted collaboration
        // typically has zero classes scheduled yet, so this row's own no-upcoming-class fallback is
        // exactly where the fact belongs. Pull-only, as required — visible only when the follower opens
        // this feed themselves.
        var linkedInstructors = await instructors
            .GetByLinkedActorIdsAsync([.. byActor.Keys.Select(id => new PlatformActorId(id))], cancellationToken)
            .ConfigureAwait(false);
        var linkedTenantsByActor = linkedInstructors
            .Where(i => i.LinkedActorId.HasValue)
            .GroupBy(i => i.LinkedActorId!.Value.Value)
            .ToDictionary(g => g.Key, g => g.Select(i => i.TenantId.Value).Distinct().ToList());

        // Studio display name per distinct studio (GetPublicOpenSlotsHandler projects only a TenantId).
        // #6316 — studioSlugs alongside it: the sheet's "where they teach" list links to /s/{slug},
        // which the sub-line's plain name never needed.
        var studioNames = new Dictionary<Guid, string>();
        var studioSlugs = new Dictionary<Guid, string>();
        var studioLogos = new Dictionary<Guid, string?>();
        foreach (var tenantId in eligible.Select(s => s.TenantId!.Value).Concat(linkedTenantsByActor.Values.SelectMany(t => t)).Distinct())
        {
            var t = await tenants.FindAsync(new TenantId(tenantId), cancellationToken).ConfigureAwait(false);
            if (t is null) continue;
            studioNames[tenantId] = t.Name;
            studioSlugs[tenantId] = t.Slug;
            studioLogos[tenantId] = t.LogoRef;
        }

        var upcoming = new Dictionary<Guid, List<PractitionerClassDto>>();
        foreach (var s in eligible.OrderBy(s => s.StartUtc))
        {
            var booked = await bookings
                .CountConfirmedForSlotAsync(new TenantId(s.TenantId!.Value), new Modules.Booking.Domain.ValueObjects.SlotId(s.SlotId), cancellationToken)
                .ConfigureAwait(false);
            var list = upcoming.TryGetValue(s.InstructorActorId!.Value, out var existing) ? existing : upcoming[s.InstructorActorId!.Value] = [];
            list.Add(new PractitionerClassDto(
                s.SlotId, s.Title, s.StartUtc, s.EndUtc,
                studioNames.GetValueOrDefault(s.TenantId.Value, ""), s.Capacity, booked));
        }

        return byActor.Values
            .Select(p =>
            {
                var has = upcoming.TryGetValue(p.ActorId, out var classes);
                // «Поки без занять» for a followed person with no upcoming class — the follow is still
                // visible and meaningful (the whole point of #2820), the row just has no event to lead with.
                // #4905 — a fresh collaboration link takes that fallback slot instead: «Тепер веде в
                // <Студія>» names the more relevant fact when one exists.
                string? subLine;
                if (has)
                {
                    subLine = null;
                }
                else
                {
                    var names = linkedTenantsByActor.TryGetValue(p.ActorId, out var tenantIds)
                        ? tenantIds.Select(id => studioNames.GetValueOrDefault(id)).Where(n => !string.IsNullOrWhiteSpace(n)).ToList()
                        : [];
                    subLine = names.Count > 0
                        ? _localizer["Feed.Practitioner.NowTeachesAt", string.Join(" · ", names)].Value
                        : _localizer["Feed.Practitioner.NoClasses"].Value;
                }

                // #6316 — the sheet's "where they teach" list, same roster linkage as the sub-line above.
                var studios = linkedTenantsByActor.TryGetValue(p.ActorId, out var teachingTenantIds)
                    ? teachingTenantIds
                        .Where(studioNames.ContainsKey)
                        .Select(id => new PractitionerStudioDto(id, studioNames[id], studioSlugs.GetValueOrDefault(id, ""), studioLogos.GetValueOrDefault(id)))
                        .ToList()
                    : (IReadOnlyList<PractitionerStudioDto>)[];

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
                    CollaborationStatus: null,
                    Slug: p.Slug,
                    Bio: p.Bio,
                    SocialLinks: p.SocialLinks,
                    GalleryRefs: p.GalleryRefs,
                    DefaultGalleryRef: p.DefaultGalleryRef,
                    Studios: studios,
                    DisciplineElements: [.. p.Disciplines.Select(d => (string?)d.Element)]);
            })
            .ToList();
    }
}
