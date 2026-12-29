// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Booking;
using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.Attendance;

internal static class AttendedBookings
{
    /// Those of <paramref name="bookings"/> the person is marked present at, in the given order.
    public static async Task<IReadOnlyList<EnrichedBookingDto>> OfAsync(
        this ISlotAttendanceProjectionClient attendance, PlatformActorId actorId, IReadOnlyList<EnrichedBookingDto> bookings, CancellationToken cancellationToken)
    {
        var outcomes = new Dictionary<Guid, IReadOnlyDictionary<Guid, SlotAttendanceOutcome>>();
        foreach (var space in bookings.GroupBy(b => b.TenantId))
        {
            Guid[] ids = [.. space.Select(b => b.SlotId).Distinct()];
            outcomes[space.Key] = await attendance.ForSlotsAsync(space.Key, ids, cancellationToken).ConfigureAwait(false);
        }

        return [.. bookings.Where(b => outcomes[b.TenantId].TryGetValue(b.SlotId, out var outcome) && outcome.MarkFor(actorId.Value) == ViewerAttendanceMark.Attended)];
    }
}
