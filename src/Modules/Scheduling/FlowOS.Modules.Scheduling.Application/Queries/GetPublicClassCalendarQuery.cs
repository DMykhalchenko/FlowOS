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

    public GetPublicClassCalendarHandler(IScheduleSlotRepository repository) => _repository = repository;

    public async Task<IReadOnlyList<PublicClassSlot>> HandleAsync(
        GetPublicClassCalendarQuery query,
        Func<Guid, Task<int>> getConfirmedCount,
        CancellationToken cancellationToken)
    {
        var slots = await _repository
            .GetInWindowAsync(query.TenantId, query.From, query.To, cancellationToken)
            .ConfigureAwait(false);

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
                slot.Capacity, booked, status, slot.PriceKopecks));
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
public sealed record PublicClassSlot(
    Guid Id,
    string Title,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    int Capacity,
    int BookedCount,
    PublicClassStatus Status,
    long? PriceKopecks);
