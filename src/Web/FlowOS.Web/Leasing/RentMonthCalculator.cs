// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Privacy;
using FlowOS.Modules.Leasing.Domain.RentCharges;
using FlowOS.Modules.Leasing.Domain.Rentals;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Leasing;

/// <summary>
/// #13165 (D52-P13) — the arithmetic of «Оренда за місяць». A row belongs to the month its class or rented window STARTS in, whenever the money came. The sums are the charges (due and settled, a late
/// cancellation included; waived and cancelled ones are not owed). The hours and the classes are only what took place, whether or not it was charged.
/// </summary>
internal static class RentMonthCalculator
{
    /// <summary>The classes of a teacher in the space that are over and were not cancelled. A lease of the whole space may leave the class without a hall.</summary>
    public static IReadOnlyList<HeldClass> HeldClasses(IEnumerable<ScheduleSlot> slots, DateTimeOffset now)
        => [.. slots
            .Where(s => s.Owner.Kind == SlotOwnerKind.Practitioner
                && s.Status is ScheduleSlotStatus.BookingOpen or ScheduleSlotStatus.Paused or ScheduleSlotStatus.Alarm
                && s.TimeRange is { } range && range.EndUtc <= now)
            .Select(s => new HeldClass(s.Id.Value, s.HallId?.Value, s.TimeRange!.Value.StartUtc, s.TimeRange!.Value.EndUtc))];

    /// <param name="slots">Every slot of the space that starts in the month, of any status.</param>
    /// <param name="requests">Every rental request of the space, of any month: a class is matched to the window it stands in.</param>
    /// <param name="hallNames">The halls the space has now.</param>
    public static IReadOnlyList<RentMonthHall> Build(
        IReadOnlyCollection<RentCharge> charges,
        IReadOnlyCollection<HallRentalRequest> requests,
        IReadOnlyCollection<ScheduleSlot> slots,
        IReadOnlyCollection<HeldClass> held,
        IReadOnlyDictionary<Guid, int> presentBySlot,
        IReadOnlyDictionary<Guid, string> hallNames,
        DateTimeOffset from,
        DateTimeOffset to,
        DateTimeOffset now)
    {
        var rows = new Dictionary<Guid, Tally>();
        Tally Of(Guid? hallId)
        {
            var key = hallId is { } id && hallNames.ContainsKey(id) ? id : Guid.Empty;
            if (!rows.TryGetValue(key, out var tally))
                rows[key] = tally = new Tally();
            return tally;
        }

        var hallByOccurrence = new Dictionary<string, Guid?>(StringComparer.Ordinal);
        foreach (var request in requests.Where(r => r.WindowStartUtc >= from && r.WindowStartUtc < to))
            hallByOccurrence[RentCharge.RentalOccurrenceRef(request.Id.Value)] = request.HallId;
        foreach (var slot in slots)
            hallByOccurrence[OccurrenceRef.ForSlot(slot.Id.Value)] = slot.HallId?.Value;

        foreach (var charge in charges)
        {
            if (charge.Status is not (RentChargeStatus.Due or RentChargeStatus.Settled)
                || !hallByOccurrence.TryGetValue(charge.OccurrenceRef, out var hallId))
                continue;

            if (charge.Status == RentChargeStatus.Settled)
                Of(hallId).Received += charge.AmountKopecks;
            else
                Of(hallId).Due += charge.AmountKopecks;
        }

        var confirmed = requests.Where(r => r.Status == HallRentalStatus.Confirmed).ToList();
        foreach (var window in confirmed.Where(r => r.WindowStartUtc >= from && r.WindowStartUtc < to && r.WindowEndUtc <= now))
            Of(window.HallId).Rented += window.WindowEndUtc - window.WindowStartUtc;

        foreach (var lesson in held)
        {
            var tally = Of(lesson.HallId);
            tally.Classes++;

            // A class inside a rented window takes no hours of its own: the window was counted whole.
            if (!confirmed.Any(r => r.HallId == lesson.HallId && r.WindowStartUtc <= lesson.StartUtc && r.WindowEndUtc >= lesson.EndUtc))
                tally.Rented += lesson.EndUtc - lesson.StartUtc;

            if (!presentBySlot.TryGetValue(lesson.SlotId, out var present))
                continue;
            if (AggregateDisclosure.IsDisclosable(present))
                tally.People += present;
            else
                tally.SmallClasses++;
        }

        return [.. rows
            .Select(r => new RentMonthHall(
                hallNames.GetValueOrDefault(r.Key) ?? string.Empty,
                r.Value.Rented, r.Value.Received, r.Value.Due, r.Value.Classes, r.Value.People, r.Value.SmallClasses))
            .OrderByDescending(h => h.SumKopecks)
            .ThenBy(h => h.Name, StringComparer.CurrentCulture)];
    }

    internal readonly record struct HeldClass(Guid SlotId, Guid? HallId, DateTimeOffset StartUtc, DateTimeOffset EndUtc);

    private sealed class Tally
    {
        public TimeSpan Rented { get; set; }
        public long Received { get; set; }
        public long Due { get; set; }
        public int Classes { get; set; }
        public int People { get; set; }
        public int SmallClasses { get; set; }
    }
}
