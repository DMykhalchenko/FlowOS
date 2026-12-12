// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.Modules.Scheduling.Application.Hiding;
namespace FlowOS.Modules.Scheduling.Application.Queries;

// Platform-wide discovery (#1496): all BookingOpen slots regardless of tenant,
// used by the /discover page. Instructor names resolved from the studio roster.
//
// Disciplines (#2500, page-canon §6c A) — the student's chosen practices are a HARD filter on
// discovery, not a rank: a practice you did not choose does not appear. Until now this query took
// no discipline at all and did not even project one, so the disciplines gate forced a choice that
// changed nothing about what the student saw.
//
// Null/empty = unfiltered, and that is not a convenience default: the same handler backs the
// FOLLOWED cells («Обране», studios, tracked actors), which are explicit subscriptions. Hiding a
// teacher you deliberately follow behind a discipline filter would be the system overruling a
// decision the human already made — the filter belongs to discovery only.
public sealed record GetPublicOpenSlotsQuery(
    DateTimeOffset From,
    DateTimeOffset To,
    IReadOnlyList<string>? Disciplines = null,
    // #9976, DEC-139 — the level a hidden teacher is dropped at. The default is the public schedules' (hidden EVERYWHERE);
    // the class catalogue is a catalogue and passes HidingLevels.Catalogue, so a teacher hidden from the catalogue is not on it.
    int HideLevel = HidingLevels.Everywhere);

public sealed class GetPublicOpenSlotsHandler
{
    private readonly IScheduleSlotRepository _slots;
    private readonly IStudioInstructorRepository _instructors;
    private readonly ISchedulingHiddenActors _hiddenActors;

    public GetPublicOpenSlotsHandler(IScheduleSlotRepository slots, IStudioInstructorRepository instructors, ISchedulingHiddenActors hiddenActors)
    {
        _slots = slots;
        _instructors = instructors;
        _hiddenActors = hiddenActors;
    }

    public async Task<IReadOnlyList<PublicSlotDto>> HandleAsync(
        GetPublicOpenSlotsQuery query,
        CancellationToken cancellationToken)
    {
        // #6765 — a by-invitation session is not discoverable, including in the followed cells this
        // handler also backs: following a teacher does not make their private sessions yours to see.
        var slots = (await _slots
            .GetAllBookingOpenByDateRangeAsync(query.From, query.To, cancellationToken)
            .ConfigureAwait(false)).Where(s => s.IsListedPublicly).ToList();

        // #9975, DEC-139 — a class of someone hidden everywhere is not a public offer.
        slots = [.. await HiddenSlotFilter.WithoutHiddenAsync(slots, _hiddenActors, _instructors, query.HideLevel, cancellationToken).ConfigureAwait(false)];

        // A slot with no discipline matches no chosen discipline, so a hard filter drops it. That is the
        // honest reading of the rule, and it makes an un-disciplined slot invisible in discovery rather
        // than quietly universal — the same silence the discipline was supposed to end.
        if (query.Disciplines is { Count: > 0 } wanted)
            slots = [.. slots.Where(s => s.Discipline is { } d && wanted.Contains(d, StringComparer.OrdinalIgnoreCase))];

        if (slots.Count == 0) return [];

        var instructorIds = slots
            .Where(s => s.InstructorId.HasValue)
            .Select(s => s.InstructorId!.Value)
            .Distinct()
            .ToList();

        var instructorMap = new Dictionary<Domain.ValueObjects.StudioInstructorId, (string DisplayName, Guid? ActorId)>();
        if (instructorIds.Count > 0)
        {
            var instructors = await _instructors
                .GetByIdsAsync(instructorIds, cancellationToken)
                .ConfigureAwait(false);
            // LinkedActorId is the practitioner's PlatformActorId (null until they consent, DEC-032).
            // The Web layer joins it to the practitioner profile for the teacher's aura + photo (#1987).
            foreach (var inst in instructors)
                instructorMap[inst.Id] = (inst.DisplayName, inst.LinkedActorId?.Value);
        }

        return slots
            .Select(s =>
            {
                var (name, actorId) = s.InstructorId.HasValue
                    ? instructorMap.GetValueOrDefault(s.InstructorId.Value)
                    : default;
                return new PublicSlotDto(
                    s.Id.Value,
                    s.TenantId?.Value,
                    s.Title,
                    s.ScheduledRange.StartUtc,
                    s.ScheduledRange.EndUtc,
                    s.Capacity ?? 0,
                    name,
                    actorId,
                    s.Discipline,
                    s.HallId?.Value,
                    s.PriceKopecks,
                    s.Owner.Kind == Domain.ValueObjects.SlotOwnerKind.Practitioner ? s.Owner.Id : null,
                    s.EventType.ToString(),
                    s.Format.ToString(),
                    s.BookingOpenedAtUtc,
                    s.IsConfidential,
                    s.RecurrenceGroupId,
                    s.PaymentTerms.Trial().Kind.ToString(),
                    s.PaymentTerms.Trial().Percent);
            })
            .ToList();
    }
}

public sealed record PublicSlotDto(
    Guid SlotId,
    // #4952 — nullable: a venue-less slot has none.
    Guid? TenantId,
    string Title,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    int Capacity,
    string? InstructorDisplayName,
    Guid? InstructorActorId,
    string? Discipline,
    // #2530 — where the class happens (see FeedSlotDto.HallId).
    Guid? HallId = null,
    // #5030 — null = no price row, 0 = free, >0 = kopecks (same convention as AvailableSlotDto and
    // PublicSlotDetail). Trailing and optional so every existing construction site keeps compiling.
    long? PriceKopecks = null,
    // #6676 — the owning practitioner's PlatformActorId, set only for a Practitioner-kind owner. A
    // venue-less slot has no StudioInstructor (the roster is tenant-local, DEC-031), so InstructorActorId
    // is null for it and the owner is the only way to say whose class it is. Trailing and optional.
    Guid? OwnerActorId = null,
    // #6767 — ScheduleEventType name, so a public/discovery row can say «Індивідуальне» instead of drawing a meter
    // for one seat. Trailing and defaulted: every existing construction site keeps compiling.
    string EventType = "Class",
    // #6978 — ClassFormat name, so a feed row never advertises the studio's city for an online class.
    string Format = "InPerson",
    // The moment the class was first opened for booking (ScheduleSlot.BookingOpenedAtUtc) — a stored fact, null for a class opened before the field existed. The sitemap's lastmod for a schedule page.
    DateTimeOffset? BookingOpenedAtUtc = null,
    // #7673 — the leader's switch: the catalogue draws one bit for it, never a count (D52-X10 Q3).
    bool Confidential = false,
    // #12147 layer 20 — the series this date belongs to (null for a single class), so «Усі дати ›» can list the others.
    Guid? RecurrenceGroupId = null,
    // #12660 — the first-class offer the class makes itself (DEC-250 D21-K2): the kind's name («None», «Free», «Percent») and the percent, so a listing reads
    // it with the figure the booking page shows. Trailing and defaulted: every existing construction site keeps compiling.
    string TrialOfferKind = "None",
    byte TrialOfferPercent = 0);
