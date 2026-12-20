// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

using FlowOS.Modules.Scheduling.Application.Hiding;

namespace FlowOS.Modules.Scheduling.Application.Queries;

// #2846 — the public event calendar's read: every bookable slot in a window, WITH capacity and booked
// count, so the anonymous discovery views (agenda/week/month) can show «Spots left / Filling up / Full ·
// join waitlist». Unlike GetAvailableSlotsQuery (available>0 only), a full class comes through. Hands over
// FACTS (capacity, booked count); the VIEW derives the display states. Draft slots are internal and a
// cancelled class is not an offer (#9201) — neither is surfaced. Read-only; no events, no invariants.
public sealed record GetPublicClassCalendarQuery(TenantId TenantId, DateTimeOffset From, DateTimeOffset To);

public sealed class GetPublicClassCalendarHandler
{
    private readonly IScheduleSlotRepository _repository;
    private readonly IStudioInstructorRepository _instructors;
    private readonly IHallRepository _halls;
    private readonly ISchedulingHiddenActors _hiddenActors;

    public GetPublicClassCalendarHandler(IScheduleSlotRepository repository, IStudioInstructorRepository instructors, IHallRepository halls, ISchedulingHiddenActors hiddenActors)
    {
        _repository = repository;
        _instructors = instructors;
        _halls = halls;
        _hiddenActors = hiddenActors;
    }

    public async Task<IReadOnlyList<PublicClassSlot>> HandleAsync(
        GetPublicClassCalendarQuery query,
        Func<Guid, Task<int>> getConfirmedCount,
        CancellationToken cancellationToken)
    {
        var slots = await _repository
            .GetInWindowAsync(query.TenantId, query.From, query.To, cancellationToken)
            .ConfigureAwait(false);

        // #9975, DEC-139 — a class of someone hidden everywhere is not on a public calendar.
        slots = await HiddenSlotFilter.WithoutHiddenAsync(slots, _hiddenActors, _instructors, cancellationToken).ConfigureAwait(false);

        // #3635 — read the roster ONCE per call, not per slot: a window of classes is many slots over a
        // handful of teachers. Same module owns both, so this crosses no boundary.
        var namesById = await GetAvailableSlotsHandler
            .InstructorNamesAsync(query.TenantId, _instructors, cancellationToken).ConfigureAwait(false);

        // #3884 — the space photo a slot falls back to when it has no cover image, and (#5454) the
        // filter row's hall label — both built from ONE `_halls.GetByTenantAsync` read, not two: reusing
        // GetAvailableSlotsHandler.HallPhotoUrlsAsync here would fetch the tenant's halls a second time
        // for the name dict alone.
        var tenantHalls = await _halls.GetByTenantAsync(query.TenantId, cancellationToken).ConfigureAwait(false);
        var photoUrlsByHallId = tenantHalls.Where(h => h.PhotoUrl is not null).ToDictionary(h => h.Id.Value, h => h.PhotoUrl!);
        var namesByHallId = tenantHalls.ToDictionary(h => h.Id.Value, h => h.Name);

        var result = new List<PublicClassSlot>();
        foreach (var slot in slots)
        {
            // Draft slots are internal, and a cancelled class is not an offer (#9201) — neither is surfaced on a
            // public discovery page. This read feeds the studio classes page, the studio home, the practitioner
            // page and the embed widget, so leaving it out here leaves it out of all four.
            if (slot.Status is ScheduleSlotStatus.Draft or ScheduleSlotStatus.Cancelled)
                continue;

            // #6765 — nor is a by-invitation session, whatever its status; #7407 — nor a class kept out of the public feed, nor a renter's class moved online (DEC-236 item 4).
            if (!slot.IsListedPublicly)
                continue;

            var booked = await getConfirmedCount(slot.Id.Value).ConfigureAwait(false);
            result.Add(new PublicClassSlot(
                slot.Id.Value, slot.Title, slot.ScheduledRange.StartUtc, slot.ScheduledRange.EndUtc,
                slot.Capacity ?? 0, (slot.Capacity ?? 0) - ClassConfidentiality.SeatsToShow(slot.IsConfidential, slot.Capacity ?? 0, (slot.Capacity ?? 0) - booked), PublicClassStatus.Open, slot.PriceKopecks,
                GetAvailableSlotsHandler.InstructorName(slot.InstructorId, namesById),
                GetAvailableSlotsHandler.ImageUrl(slot.CoverImageUrl, slot.HallId?.Value, photoUrlsByHallId),
                slot.Description,
                slot.InstructorId?.Value,
                slot.Discipline,
                slot.HallId is { } hallId && namesByHallId.TryGetValue(hallId.Value, out var hallName) ? hallName : null,
                slot.HallId?.Value,
                EventType: slot.EventType.ToString(),
                Format: slot.Format.ToString(),
                BookingOpenedAtUtc: slot.BookingOpenedAtUtc,
                Confidential: slot.IsConfidential,
                TrialOfferKind: slot.PaymentTerms.Trial().Kind.ToString(),
                TrialOfferPercent: slot.PaymentTerms.Trial().Percent,
                SecondDiscipline: SlotSecondDiscipline.Of(slot)));
        }

        return result;
    }
}

// The public read status — DOMAIN facts only (#2846): Open (BookingOpen) or Cancelled. «Full» and
// «Filling up» are VIEW-derived from Capacity − BookedCount, never a backend status.
public enum PublicClassStatus
{
    Open,
    Cancelled,
}

// PriceKopecks (#3391) — null and 0 both mean "no money is required to attend": BookingPaymentFlowResolver
// keys off `PriceKopecks is > 0`, so a slot the host never priced is booked with no payment at all. The view
// therefore renders BOTH as «Безкоштовно» and never as a blank; the read hands the raw nullable through so
// the distinction stays available to a consumer that has a reason to care.
// InstructorName (#3635) — who teaches this class, the field a client actually chooses by and the one
// this projection carried nothing about. LAST and OPTIONAL: a positional record is a public contract, so
// every existing construction site keeps compiling. Null means the row cannot name a teacher — no
// instructor on the slot, or the roster entry is gone — and the view then shows nothing rather than a
// guess, the same rule the price follows.
public sealed record PublicClassSlot(
    Guid Id,
    string Title,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    int Capacity,
    int BookedCount,
    PublicClassStatus Status,
    long? PriceKopecks,
    string? InstructorName = null,
    // #3884 — the slot's own cover image, or its hall's photo, or nothing: see GetAvailableSlotsHandler.ImageUrl.
    string? ImageUrl = null,
    // #5446 — the studio's own class blurb, straight off ScheduleSlot.Description; null = no description,
    // and the view renders nothing rather than a placeholder (same absence rule as InstructorName/ImageUrl).
    string? Description = null,
    // #5454 — a stable filter key alongside InstructorName: two instructors sharing a display name would
    // otherwise merge under one filter chip. Straight off ScheduleSlot.InstructorId.
    Guid? InstructorId = null,
    // #5454 — the taxonomy SLUG, straight off ScheduleSlot.Discipline (same value the free-trial
    // eligibility check already reads via PublicSlotDetail.Discipline). The view resolves it to a
    // display label via DisciplineDisplayName.Resolve — which, like every other caller of that shared
    // helper, falls back to the raw slug itself only if the platform taxonomy no longer contains it
    // (a renamed or removed entry against stale slot data); this is not a new gap introduced here.
    string? Discipline = null,
    // #5454 — the hall's display name, resolved the same way ImageUrl's hall-photo fallback already is;
    // null = no hall on the slot, or the hall record is gone (same absence rule as InstructorName).
    string? HallName = null,
    // #5470 code review — a stable filter key alongside HallName, same reasoning as InstructorId
    // alongside InstructorName: `Hall.Create`/`Update` enforce no per-tenant name uniqueness, so two
    // distinct halls sharing a display name would otherwise merge under one filter chip and match
    // slots from both rooms.
    Guid? HallId = null,
    // #6749 — the teacher's photo as an opaque media ref (FlowOSUser.AvatarRef), the same value
    // EventDetail's teacher row reads. Never filled by this handler: the photo lives in the platform user
    // store, which the Scheduling module does not reference — the Web-layer PublicScheduleClient resolves
    // it in one batch per window. Null = no linked actor or no photo; the view then draws the initial.
    string? TeacherAvatarRef = null,
    // #6767 — ScheduleEventType name; the public classes page draws «Індивідуальне» in place of the fill dots.
    string EventType = "Class",
    // #7178 / DEC-163 — "InPerson" | "Online". Online: the card says «Онлайн» where a hall would be. Only the format
    // travels, never the meeting link (DEC-163 п.4: the link is for a confirmed participant, not a public card).
    string Format = "InPerson",
    // #9977, DEC-139 — whether the teacher may be NAMED in public MARKUP (JSON-LD): false when the person behind the class is hidden from the catalogue (or the hiding projection is not seeded). The class and the name on its
    // card are untouched (a catalogue hide keeps classes, DEC-139 item 4); only a structured-data «performer» is withheld, because the markup is what search and AI answers read. Set by the Web layer, which holds the projection.
    bool InstructorNameableInMarkup = true,
    // #10148 — when the class was published (first opened for booking), straight off ScheduleSlot.BookingOpenedAtUtc; null for a class opened before the field existed. Says Offer.validFrom in the
    // Event markup; absent means the markup has no validFrom (nothing is filled backwards).
    DateTimeOffset? BookingOpenedAtUtc = null,
    // #7673 (D49-D12, D52-X10 Q3) — a confidential class on a public surface is one bit, «Є місця» / «Запис закрито», and no counter. The producer has already collapsed the count (it reports the whole capacity as free
    // while the class is open), so a view that forgets this flag still shows no registered number; the flag lets a view draw the bit instead of a number of seats.
    bool Confidential = false,
    // #12660 (#7424) — the class's own first-class offer, TrialOfferKind name («None» | «Free» | «Percent») and its percent: what a listing needs to draw the same mark the booking page offers. Straight off PaymentTerms.Trial().
    string TrialOfferKind = "None",
    byte TrialOfferPercent = 0,
    // D49-D8 (#7669): the one other discipline of a class of two, so the schedule's discipline filter finds the class by either.
    string? SecondDiscipline = null);
