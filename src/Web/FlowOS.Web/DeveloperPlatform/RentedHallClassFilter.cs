// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.DeveloperPlatform.Application.Webhooks;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.DeveloperPlatform;

// Owner ruling 2026-12-14: a class a teacher holds in a rented hall carries the hall's tenant, but its events are the
// teacher's, so the hall studio's apps do not get them.
public sealed class RentedHallClassFilter(
    IScheduleSlotRepository slots,
    IBookingRepository bookings,
    IActOccurrenceRepository occurrences) : IWebhookEventFilter
{
    public async Task<bool> IsHiddenAsync(TenantId tenantId, string payload, CancellationToken cancellationToken)
    {
        using var document = JsonDocument.Parse(payload);
        var root = document.RootElement;
        var slotId = IdOf(root, "SlotId") ?? IdOf(root, "FirstSlotId");
        if (slotId is null && IdOf(root, "BookingId") is { } bookingId)
        {
            var booking = await bookings.FindAsync(new BookingId(bookingId), tenantId, cancellationToken).ConfigureAwait(false);
            if (booking is null)
                return true;
            slotId = booking.SlotId.Value;
        }

        if (slotId is null && IdOf(root, "OccurrenceId") is { } occurrenceId)
        {
            var found = await occurrences.FindSlotsOfAsync([occurrenceId], cancellationToken).ConfigureAwait(false);
            if (!found.TryGetValue(occurrenceId, out var classOfOccurrence))
                return true;
            slotId = classOfOccurrence;
        }

        if (slotId is not { } id)
            return false;

        // A class that cannot be read is not shown: whose it was is unknown.
        var slot = await slots.FindByIdAsync(new ScheduleSlotId(id), cancellationToken).ConfigureAwait(false);
        return slot is null || slot.Owner.Kind == SlotOwnerKind.Practitioner;
    }

    private static Guid? IdOf(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var value))
            return null;
        if (value.ValueKind == JsonValueKind.Object && value.TryGetProperty("Value", out var inner))
            value = inner;
        return value.ValueKind == JsonValueKind.String && value.TryGetGuid(out var id) ? id : null;
    }
}
