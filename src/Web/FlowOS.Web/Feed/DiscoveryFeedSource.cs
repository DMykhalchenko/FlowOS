using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Profile;

namespace FlowOS.Web.Feed;

internal sealed class DiscoveryFeedSource
{
    private readonly GetPublicOpenSlotsHandler _handler;
    private readonly ITenantRepository _tenants;
    private readonly IHallRepository _halls;
    private readonly GetOwnPractitionerProfileHandler _profiles;
    private readonly IPersonAvatarClient _personAvatar;

    public DiscoveryFeedSource(
        GetPublicOpenSlotsHandler handler,
        ITenantRepository tenants,
        IHallRepository halls,
        GetOwnPractitionerProfileHandler profiles,
        IPersonAvatarClient personAvatar)
    {
        _handler = handler;
        _tenants = tenants;
        _halls = halls;
        _profiles = profiles;
        _personAvatar = personAvatar;
    }

    // disciplineFilter is passed ONLY by the Discover cell (page-canon §6c A). The followed-teacher /
    // followed-studio / tracked-actor cells reuse this source and deliberately pass none: those are
    // explicit subscriptions, and filtering out someone you chose to follow would be the system
    // overruling a decision the human already made.
    public async Task<IReadOnlyList<DiscoverySlotFeedItemDto>> GetAsync(
        DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken,
        IReadOnlySet<Guid>? instructorFilter = null,
        IReadOnlySet<Guid>? studioFilter = null,
        IReadOnlyList<string>? disciplineFilter = null)
    {
        var slots = await _handler
            .HandleAsync(new GetPublicOpenSlotsQuery(from, to, disciplineFilter), cancellationToken)
            .ConfigureAwait(false);

        // «Мої вчителі» (#2061b1) / «Мої студії» (#2061b2) reuse this source scoped to followed teachers/studios.
        if (instructorFilter is not null)
            slots = [.. slots.Where(s => s.InstructorActorId is { } aid && instructorFilter.Contains(aid))];
        if (studioFilter is not null)
            slots = [.. slots.Where(s => studioFilter.Contains(s.TenantId))];

        if (slots.Count == 0) return [];

        var tenantInfo = new Dictionary<Guid, (string Name, string Slug, string? City)>();
        foreach (var tenantId in slots.Select(s => s.TenantId).Distinct())
        {
            var tenant = await _tenants.FindAsync(new TenantId(tenantId), cancellationToken).ConfigureAwait(false);
            if (tenant is not null)
                tenantInfo[tenantId] = (tenant.Name, tenant.Slug, tenant.AddressLocality);
        }

        // #2530 — where the class happens. Location was hardcoded null here, so every discovered class
        // happened NOWHERE — and in a feed of studios you have never visited, the place is half the
        // decision.
        var hallNames = new Dictionary<Guid, string>();
        foreach (var tenantId in slots.Where(s => s.HallId.HasValue).Select(s => s.TenantId).Distinct())
        {
            foreach (var hall in await _halls.GetByTenantAsync(new TenantId(tenantId), cancellationToken).ConfigureAwait(false))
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
        foreach (var actorId in teacherActorIds)
        {
            var profile = await _profiles
                .HandleAsync(new GetOwnPractitionerProfileQuery(actorId), cancellationToken)
                .ConfigureAwait(false);
            var primary = profile?.Disciplines.Count > 0 ? profile.Disciplines[0] : null;
            teacherInfo[actorId.Value] = (primary?.Element, faces.GetValueOrDefault(actorId.Value));
        }

        return slots
            .Select(s =>
            {
                var (name, slug, city) = tenantInfo.GetValueOrDefault(s.TenantId, (string.Empty, string.Empty, null));
                var (element, avatarRef) = s.InstructorActorId is { } aid
                    ? teacherInfo.GetValueOrDefault(aid)
                    : default;
                return new DiscoverySlotFeedItemDto(
                    s.SlotId,
                    s.Title,
                    s.StartUtc,
                    s.EndUtc,
                    name,
                    slug,
                    s.InstructorDisplayName,
                    s.Capacity,
                    element,
                    avatarRef,
                    FeedSlotMapper.Place(s.HallId, hallNames, city));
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
    string? InstructorElement,
    string? InstructorAvatarRef,
    string? Place = null) : IEventFeedItem
{
    Guid IFeedItem.Id => SlotId;
    DateTimeOffset IFeedItem.FeedTime => StartUtc;
    // The teacher's accumulated-discipline aura (component-canon §7): hue ← the person's disciplines.
    string? IFeedItem.AccentElement => InstructorElement;
    FeedItemKind IFeedItem.Kind => FeedItemKind.Schedule;
    string? IEventFeedItem.InstructorName => InstructorDisplayName;
    // Raw avatar ref (like NewStudentFeedItem); FlowCard builds the /media/{ref} URL.
    string? IEventFeedItem.InstructorPhotoUrl => InstructorAvatarRef;
    string? IEventFeedItem.StudioPhotoUrl => null;
    string? IEventFeedItem.Location => Place;
    int? IEventFeedItem.CapacityBooked => null;
    Guid? IEventFeedItem.BookingId => null;
}
