using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Localization;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Feed;

// Discover, projected by PERSON (#2519, page-canon §6c A). The cell used to be keyed by SlotId: a
// practitioner with five open classes was five rows, and one with none did not exist at all — however
// exactly they matched your practice, which is precisely the person you have not met yet.
//
// The consequence canon states out loud: Discover is NOT a time axis. A person is not an event, and a
// matching practitioner with an empty schedule has no time to be placed at. It is a relationship feed,
// the same nature «Нові учні» already has — ordered by relevance, not by the clock.
internal sealed class PractitionerDiscoveryFeedSource
{
    private readonly GetPractitionersByDisciplineHandler _practitioners;
    private readonly GetPublicOpenSlotsHandler _slots;
    private readonly IStudioCollaborationRepository _collaborations;
    private readonly IStringLocalizer<PublicResource> _localizer;

    public PractitionerDiscoveryFeedSource(
        GetPractitionersByDisciplineHandler practitioners,
        GetPublicOpenSlotsHandler slots,
        IStudioCollaborationRepository collaborations,
        IStringLocalizer<PublicResource> localizer)
    {
        _practitioners = practitioners;
        _slots = slots;
        _collaborations = collaborations;
        _localizer = localizer;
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

        var byActor = new Dictionary<Guid, PractitionerProfileDto>();
        foreach (var discipline in disciplines)
        {
            var found = await _practitioners
                .HandleAsync(new GetPractitionersByDisciplineQuery(discipline), cancellationToken)
                .ConfigureAwait(false);

            // A practitioner who teaches two of your practices is still one person, not two rows.
            foreach (var profile in found)
                byActor.TryAdd(profile.ActorId, profile);
        }

        if (byActor.Count == 0) return [];

        // One read for the whole cell, not one per row: the studio's standing with every practitioner it
        // has ever engaged. A row with no entry has no standing — and that is exactly the invitable case.
        var standing = new Dictionary<Guid, string>();
        if (studioTenantId is { } tenant)
        {
            foreach (var c in await _collaborations.GetByTenantAsync(tenant, 0, int.MaxValue, cancellationToken).ConfigureAwait(false))
                standing[c.PractitionerActorId.Value] = c.Status.ToString();
        }

        // Their upcoming classes, already discipline-filtered by the same rule the feed applies (#2500),
        // so a Yoga teacher's Capoeira class does not count toward what they have *for you*.
        var slots = await _slots
            .HandleAsync(new GetPublicOpenSlotsQuery(from, to, disciplines), cancellationToken)
            .ConfigureAwait(false);

        var upcoming = slots
            .Where(s => s.InstructorActorId.HasValue && byActor.ContainsKey(s.InstructorActorId.Value))
            .GroupBy(s => s.InstructorActorId!.Value)
            .ToDictionary(
                g => g.Key,
                g => (IReadOnlyList<PractitionerClassDto>)[.. g
                    .OrderBy(s => s.StartUtc)
                    .Select(s => new PractitionerClassDto(s.SlotId, s.Title, s.StartUtc, s.EndUtc))]);

        return byActor.Values
            .Select(p =>
            {
                // The detail sheet carries the classes rather than fetching them: the family's own law
                // (SpaceDetail, StudentDetail) is that the item is fully known from the already-loaded
                // row. It is also the ADR-0014 hazard avoided by construction — a component that queries
                // on its own races the page it opened over the circuit's single scoped DbContext (#2453).
                var has = upcoming.TryGetValue(p.ActorId, out var classes);
                // The sub-line is what this person has FOR YOU. «Поки без занять» is a state, not an
                // apology — an unscheduled practitioner of your practice is exactly the one you have
                // not met yet, and «Стежити» is a complete answer to meeting them.
                var subLine = has
                    ? _localizer["Feed.Practitioner.Upcoming", classes!.Count].Value
                    : _localizer["Feed.Practitioner.NoClasses"].Value;

                return new PractitionerFeedItemDto(
                    p.ActorId,
                    p.DisplayName,
                    p.AvatarRef,
                    [.. p.Disciplines.Select(d => d.Name)],
                    p.Disciplines.FirstOrDefault()?.Element,
                    p.Location,
                    has ? classes! : [],
                    p.CreatedAtUtc,
                    subLine,
                    ProfileId: p.Id,
                    CollaborationStatus: standing.GetValueOrDefault(p.ActorId));
            })
            .ToList();
    }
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
    string SubLine,
    // #2543 — the practitioner's PROFILE id and the studio's standing with them. Both are null in the
    // student's Discover, which has no studio and no invite to offer; the host's «Практики» cell fills
    // them so the dock can show what the DOMAIN allows rather than a key that would be refused.
    Guid? ProfileId = null,
    string? CollaborationStatus = null) : IEventFeedItem
{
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
    string IFeedItem.Title => SubLine;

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
    string? IEventFeedItem.InstructorName => DisplayName;
    string? IEventFeedItem.InstructorPhotoUrl => AvatarRef;
    string IEventFeedItem.StudioName => string.Join(" · ", Disciplines);
    string? IEventFeedItem.StudioPhotoUrl => null;
    string? IEventFeedItem.Location => City;
    int IEventFeedItem.CapacityTotal => 0;
    int? IEventFeedItem.CapacityBooked => null;
    Guid? IEventFeedItem.BookingId => null;
}

// One of the practitioner's upcoming classes, carried on the row so the detail needs no query of its own.
public sealed record PractitionerClassDto(
    Guid SlotId,
    string Title,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc);
