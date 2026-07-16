using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Localization;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Profile;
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
internal sealed class FollowedPeopleFeedSource
{
    private readonly IEdgeRepository _edges;
    private readonly IPractitionerClient _practitioners;
    private readonly GetPublicOpenSlotsHandler _slots;
    private readonly ITenantRepository _tenants;
    private readonly IBookingRepository _bookings;
    private readonly IPersonAvatarClient _personAvatar;
    private readonly IStringLocalizer<PublicResource> _localizer;

    public FollowedPeopleFeedSource(
        IEdgeRepository edges,
        IPractitionerClient practitioners,
        GetPublicOpenSlotsHandler slots,
        ITenantRepository tenants,
        IBookingRepository bookings,
        IPersonAvatarClient personAvatar,
        IStringLocalizer<PublicResource> localizer)
    {
        _edges = edges;
        _practitioners = practitioners;
        _slots = slots;
        _tenants = tenants;
        _bookings = bookings;
        _personAvatar = personAvatar;
        _localizer = localizer;
    }

    public async Task<IReadOnlyList<PractitionerFeedItemDto>> GetAsync(
        PlatformActorId followerId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        var followed = await _edges.GetFollowedActorsAsync(followerId, cancellationToken).ConfigureAwait(false);
        if (followed.Count == 0) return [];

        // Resolve each followed actor's practitioner profile. A followed actor with no practitioner
        // profile (you followed someone who does not teach) simply produces no person card — there is no
        // profile to show. Sequential awaits (not concurrent) so the circuit's scoped DbContext is safe
        // (ADR-0014 hazard is concurrent operations, not sequential ones).
        var byActor = new Dictionary<Guid, Modules.Practitioner.Application.Queries.PractitionerProfileDto>();
        foreach (var actor in followed)
        {
            var profile = await _practitioners.GetOwnProfileAsync(actor, cancellationToken).ConfigureAwait(false);
            if (profile is not null)
                byActor.TryAdd(profile.ActorId, profile);
        }

        if (byActor.Count == 0) return [];

        // Their upcoming public classes — NOT discipline-filtered (you follow the person, so all their
        // public classes count), then narrowed to the followed set.
        var slots = await _slots
            .HandleAsync(new GetPublicOpenSlotsQuery(from, to, null), cancellationToken)
            .ConfigureAwait(false);

        var eligible = slots
            .Where(s => s.InstructorActorId.HasValue && byActor.ContainsKey(s.InstructorActorId.Value))
            .ToList();

        // Face comes from the PERSON, one call for the whole cell (#2681).
        var faces = await _personAvatar
            .GetManyAsync([.. byActor.Keys.Select(id => new PlatformActorId(id))], cancellationToken)
            .ConfigureAwait(false);

        // Studio display name per distinct studio (GetPublicOpenSlotsHandler projects only a TenantId).
        var studioNames = new Dictionary<Guid, string>();
        foreach (var tenantId in eligible.Select(s => s.TenantId).Distinct())
        {
            var t = await _tenants.FindAsync(new TenantId(tenantId), cancellationToken).ConfigureAwait(false);
            if (t is not null) studioNames[tenantId] = t.Name;
        }

        var upcoming = new Dictionary<Guid, List<PractitionerClassDto>>();
        foreach (var s in eligible.OrderBy(s => s.StartUtc))
        {
            var booked = await _bookings
                .CountConfirmedForSlotAsync(new TenantId(s.TenantId), new Modules.Booking.Domain.ValueObjects.SlotId(s.SlotId), cancellationToken)
                .ConfigureAwait(false);
            var list = upcoming.TryGetValue(s.InstructorActorId!.Value, out var existing) ? existing : upcoming[s.InstructorActorId!.Value] = [];
            list.Add(new PractitionerClassDto(
                s.SlotId, s.Title, s.StartUtc, s.EndUtc,
                studioNames.GetValueOrDefault(s.TenantId, ""), s.Capacity, booked));
        }

        return byActor.Values
            .Select(p =>
            {
                var has = upcoming.TryGetValue(p.ActorId, out var classes);
                // «Поки без занять» for a followed person with no upcoming class — the follow is still
                // visible and meaningful (the whole point of #2820), the row just has no event to lead with.
                var subLine = has ? null : _localizer["Feed.Practitioner.NoClasses"].Value;

                return new PractitionerFeedItemDto(
                    p.ActorId,
                    p.DisplayName,
                    faces.GetValueOrDefault(p.ActorId),
                    [.. p.Disciplines.Select(d => d.Name)],
                    p.Disciplines.FirstOrDefault()?.Element,
                    p.Location,
                    has ? classes! : [],
                    p.CreatedAtUtc,
                    subLine,
                    ProfileId: p.Id,
                    CollaborationStatus: null);
            })
            .ToList();
    }
}
