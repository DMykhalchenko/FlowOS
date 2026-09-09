// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.Entities;

namespace FlowOS.Modules.Scheduling.Application.Queries;

// #2846 — the public event calendar's read: every publicly-relevant slot in a window, WITH capacity and
// booked count, so the anonymous discovery views (agenda/week/month) can show «Spots left / Filling up /
// Full · join waitlist» and «Cancelled». Unlike GetAvailableSlotsQuery (BookingOpen + available>0 only),
// this returns both BookingOpen AND Cancelled slots — a class the studio planned and then cancelled is
// public information — and hands over FACTS (capacity, booked count, cancelled-or-not); the VIEW derives
// the display states. Draft slots are internal and never surfaced. Read-only; no events, no invariants.
public sealed record GetPublicClassCalendarQuery(TenantId TenantId, DateTimeOffset From, DateTimeOffset To);

public sealed class GetPublicClassCalendarHandler
{
    private readonly IScheduleSlotRepository _repository;
    private readonly IStudioInstructorRepository _instructors;
    private readonly IHallRepository _halls;

    public GetPublicClassCalendarHandler(IScheduleSlotRepository repository, IStudioInstructorRepository instructors, IHallRepository halls)
    {
        _repository = repository;
        _instructors = instructors;
        _halls = halls;
    }

    public async Task<IReadOnlyList<PublicClassSlot>> HandleAsync(
        GetPublicClassCalendarQuery query,
        Func<Guid, Task<int>> getConfirmedCount,
        CancellationToken cancellationToken)
    {
        var slots = await _repository
            .GetInWindowAsync(query.TenantId, query.From, query.To, cancellationToken)
            .ConfigureAwait(false);

        // #3635 — read the roster ONCE per call, not per slot: a window of classes is many slots over a
        // handful of teachers. Same module owns both, so this crosses no boundary.
        var namesById = await GetAvailableSlotsHandler
            .InstructorNamesAsync(query.TenantId, _instructors, cancellationToken).ConfigureAwait(false);

        // #3884 — same reasoning, for the space photo a slot falls back to when it has no cover image.
        var photoUrlsByHallId = await GetAvailableSlotsHandler
            .HallPhotoUrlsAsync(query.TenantId, _halls, cancellationToken).ConfigureAwait(false);

        var result = new List<PublicClassSlot>();
        foreach (var slot in slots)
        {
            // Draft slots are internal — never surfaced on a public discovery page.
            if (slot.Status == ScheduleSlotStatus.Draft)
                continue;

            var booked = await getConfirmedCount(slot.Id.Value).ConfigureAwait(false);
            var status = slot.Status == ScheduleSlotStatus.Cancelled
                ? PublicClassStatus.Cancelled
                : PublicClassStatus.Open;
            result.Add(new PublicClassSlot(
                slot.Id.Value, slot.Title, slot.TimeRange.StartUtc, slot.TimeRange.EndUtc,
                slot.Capacity, booked, status, slot.PriceKopecks,
                GetAvailableSlotsHandler.InstructorName(slot.InstructorId, namesById),
                GetAvailableSlotsHandler.ImageUrl(slot.CoverImageUrl, slot.HallId?.Value, photoUrlsByHallId),
                slot.Description));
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
    string? Description = null);
