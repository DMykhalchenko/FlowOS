// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

using FlowOS.Modules.Scheduling.Application.Hiding;

namespace FlowOS.Modules.Scheduling.Application.Queries;

public sealed record GetAvailableSlotsQuery(TenantId TenantId, DateTimeOffset From, DateTimeOffset To);

public sealed class GetAvailableSlotsHandler
{
    private readonly IScheduleSlotRepository _repository;
    private readonly IStudioInstructorRepository _instructors;
    private readonly IHallRepository _halls;
    private readonly ISchedulingHiddenActors _hiddenActors;

    public GetAvailableSlotsHandler(IScheduleSlotRepository repository, IStudioInstructorRepository instructors, IHallRepository halls, ISchedulingHiddenActors hiddenActors)
    {
        _repository = repository;
        _instructors = instructors;
        _halls = halls;
        _hiddenActors = hiddenActors;
    }

    public async Task<IReadOnlyList<AvailableSlotDto>> HandleAsync(
        GetAvailableSlotsQuery query,
        Func<Guid, Task<int>> getConfirmedCount,
        CancellationToken cancellationToken)
    {
        // #6765 — a by-invitation session is offered to nobody but the person it was created for.
        var slots = (await _repository
            .GetBookingOpenByDateRangeAsync(query.TenantId, query.From, query.To, cancellationToken)
            .ConfigureAwait(false)).Where(s => s.IsListedPublicly).ToList();

        // #9975, DEC-139 — a class of someone hidden everywhere is not offered.
        slots = [.. await HiddenSlotFilter.WithoutHiddenAsync(slots, _hiddenActors, _instructors, cancellationToken).ConfigureAwait(false)];

        // #3635 — the roster is read ONCE per call and mapped in memory, not looked up per slot: a week of
        // classes is many slots over a handful of teachers, and a lookup per row would be the same query
        // repeated. Same module (Scheduling owns both the slot and the roster), so this crosses no boundary.
        var namesById = await InstructorNamesAsync(query.TenantId, _instructors, cancellationToken).ConfigureAwait(false);

        // #3884 — same reasoning as the roster above, for the space photo a slot falls back to when it has
        // no cover image of its own.
        var halls = await _halls.GetByTenantAsync(query.TenantId, cancellationToken).ConfigureAwait(false);
        var photoUrlsByHallId = PhotoUrls(halls);
        var namesByHallId = halls.ToDictionary(h => h.Id.Value, h => h.Name);

        var result = new List<AvailableSlotDto>();
        foreach (var slot in slots)
        {
            var confirmed = await getConfirmedCount(slot.Id.Value).ConfigureAwait(false);
            var available = (slot.Capacity ?? 0) - confirmed;
            if (available > 0)
                result.Add(new AvailableSlotDto(
                    slot.Id.Value, slot.Title, slot.ScheduledRange.StartUtc, slot.ScheduledRange.EndUtc,
                    slot.Capacity ?? 0, ClassConfidentiality.SeatsToShow(slot.IsConfidential, slot.Capacity ?? 0, available), InstructorName(slot.InstructorId, namesById),
                    ImageUrl(slot.CoverImageUrl, slot.HallId?.Value, photoUrlsByHallId),
                    slot.PriceKopecks,
                    slot.Owner.Kind == SlotOwnerKind.Practitioner ? slot.Owner.Id : null,
                    slot.EventType.ToString(),
                    slot.InstructorId?.Value,
                    slot.Format.ToString(),
                    Confidential: slot.IsConfidential,
                    HallName: slot.HallId is { } hall ? namesByHallId.GetValueOrDefault(hall.Value) : null));
        }

        return result;
    }

    // #3884 — an event's own cover image, or the space it is held in, or nothing: the same fallback chain
    // every public-page image reads, resolved once here rather than in each Web-layer client.
    // #4952 — hallId is nullable: a venue-less slot (or a studio's off-site one) has no hall photo to fall
    // back to, so it stays null rather than being looked up against Guid.Empty.
    public static string? ImageUrl(
        string? coverImageUrl, Guid? hallId, IReadOnlyDictionary<Guid, string> photoUrlsByHallId) =>
        coverImageUrl ?? (hallId.HasValue && photoUrlsByHallId.TryGetValue(hallId.Value, out var photoUrl) ? photoUrl : null);

    public static async Task<IReadOnlyDictionary<Guid, string>> HallPhotoUrlsAsync(
        TenantId tenantId, IHallRepository halls, CancellationToken cancellationToken) =>
        PhotoUrls(await halls.GetByTenantAsync(tenantId, cancellationToken).ConfigureAwait(false));

    private static Dictionary<Guid, string> PhotoUrls(IEnumerable<Hall> halls) =>
        halls.Where(h => h.PhotoUrl is not null).ToDictionary(h => h.Id.Value, h => h.PhotoUrl!);

    // A slot may carry no instructor at all (the field is nullable on the aggregate), and a roster entry
    // may have been removed after the slot was created. Both cases yield null — the row then reads exactly
    // as it did before this feature, which is the correct fallback: a public page must not invent a name.
    // Public rather than internal so the mapping can be asserted directly. It is the whole behaviour of
    // #3635 — a name, or deliberately nothing — and testing it only through a rendered card would mean a
    // green test whenever the row simply stopped showing teachers at all.
    public static string? InstructorName(
        Domain.ValueObjects.StudioInstructorId? instructorId, IReadOnlyDictionary<Guid, string> namesById) =>
        instructorId is { } id && namesById.TryGetValue(id.Value, out var name) ? name : null;

    public static async Task<IReadOnlyDictionary<Guid, string>> InstructorNamesAsync(
        TenantId tenantId, IStudioInstructorRepository instructors, CancellationToken cancellationToken)
    {
        var roster = await instructors.GetByTenantAsync(tenantId, cancellationToken).ConfigureAwait(false);
        return roster.ToDictionary(i => i.Id.Value, i => i.DisplayName);
    }
}

// #3635 — InstructorName is LAST and OPTIONAL on purpose: a positional record is a public contract,
// and every existing construction site keeps compiling. Null means "this row cannot name a teacher" —
// either the slot carries no instructor, or the roster entry is gone — and a public row must then say
// nothing rather than invent one.
public sealed record AvailableSlotDto(
    Guid Id,
    string Title,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    int Capacity,
    int Available,
    string? InstructorName = null,
    // #3884 — the slot's own cover image, or its hall's photo, or nothing: see GetAvailableSlotsHandler.ImageUrl.
    string? ImageUrl = null,
    // #5030 — null = no price row, 0 = free, >0 = kopecks (same convention as PublicSlotDetail.PriceKopecks
    // and PublicClassSlot.PriceKopecks). Trailing and optional so every existing construction site keeps
    // compiling. Before this the studio home page's upcoming-classes row and the practitioner profile's
    // sessions row were the only two public surfaces with no way to show a price at all.
    long? PriceKopecks = null,
    // #6793 — the owning practitioner's actor id when the slot is practitioner-owned (a class rented under a
    // HostLease), null for a studio-owned slot. A rented class has no roster instructor, so InstructorName is
    // null for it; the caller that may reach Practitioner names the teacher from this. Scheduling cannot —
    // it does not reference Practitioner — so it carries the opaque id and nothing more.
    Guid? PractitionerOwnerId = null,
    // #6825 — ScheduleEventType name, so the studio-home schedule draws the same card the classes list does and a
    // one-to-one session keeps its #6767 reading (no dots, no «N з M») instead of six dots and «1 з 1».
    string EventType = "Class",
    // #6926 — the roster instructor behind InstructorName, so a caller that already holds the studio's teachers can draw
    // the face (the photo is the PERSON's, FlowOSUser.AvatarRef, which Scheduling cannot read). Null = no instructor.
    Guid? InstructorId = null,
    // #7178 / DEC-163 — "InPerson" | "Online", so the studio-home card says «Онлайн». Never the meeting link.
    string Format = "InPerson",
    // #7673 (D49-D12, D52-X10 Q3) — a confidential class on a public surface is one bit, «Є місця» / «Запис закрито», and no counter. The producer has already collapsed the count (it reports the whole capacity as free
    // while the class is open), so a view that forgets this flag still shows no registered number; the flag lets a view draw the bit instead of a number of seats.
    bool Confidential = false,
    // #14101 (board EventMoveOwn) — the hall the class is held in, for a row that tells two classes of one name apart. Null = no hall.
    string? HallName = null);
