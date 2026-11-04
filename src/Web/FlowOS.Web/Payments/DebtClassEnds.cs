// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Payments;

/// <summary>
/// #9386 — when the class behind a debt ended. Payments names no booking and Booking names no time, so the Web layer composes the reads: the order's subject
/// reference ("booking-&lt;guid&gt;") gives the booking, Booking gives its slot, Scheduling gives the slot's end. A debt whose subject is not a booking (a shop
/// order, a membership) or whose slot is gone is simply absent, and the caller falls back to the order's own date.
/// </summary>
internal static class DebtClassEnds
{
    public static async Task<IReadOnlyDictionary<string, DateTimeOffset>> ResolveAsync(
        IServiceProvider services, TenantId tenantId, IReadOnlyCollection<string> subjectRefs, CancellationToken cancellationToken)
    {
        var bookingOf = new Dictionary<string, Guid>();
        foreach (var subjectRef in subjectRefs.Distinct())
            if (BookingPaymentOrderId.TryParseBookingId(subjectRef, out var bookingId))
                bookingOf[subjectRef] = bookingId;

        if (bookingOf.Count == 0)
            return new Dictionary<string, DateTimeOffset>();

        var slotOfBooking = await services.GetRequiredService<IBookingSlotLookup>()
            .GetSlotIdsAsync([.. bookingOf.Values.Distinct().Select(id => new BookingId(id))], cancellationToken)
            .ConfigureAwait(false);
        var slots = await services.GetRequiredService<GetSlotsByIdsQueryHandler>()
            .HandleAsync(new GetSlotsByIdsQuery(tenantId, [.. slotOfBooking.Values.Distinct()]), cancellationToken)
            .ConfigureAwait(false);
        var endOfSlot = slots.ToDictionary(s => s.Id, s => s.EndUtc);

        var result = new Dictionary<string, DateTimeOffset>();
        foreach (var (subjectRef, bookingId) in bookingOf)
            if (slotOfBooking.TryGetValue(new BookingId(bookingId), out var slotId) && endOfSlot.TryGetValue(slotId, out var end))
                result[subjectRef] = end;

        return result;
    }
}
