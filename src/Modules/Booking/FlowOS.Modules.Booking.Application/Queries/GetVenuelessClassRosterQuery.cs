// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Application.Queries;

/// <summary>
/// #10828 layer 3g (D52-X43, boards EventOwnerSolo / DeskEventOwnerSolo) — who holds a seat in a class that has NO studio: an independent teacher's own class.
/// Its bookings carry no tenant and no CRM client — the subject is the person who booked (a <see cref="BookingSubjectKind.PlatformActor"/>) — so
/// <see cref="GetClassRosterQuery"/> cannot see them. The slot id is the scope; the caller decides that the viewer owns the class (Scheduling's fact, not Booking's).
/// </summary>
public sealed record GetVenuelessClassRosterQuery(SlotId SlotId);

/// <param name="ParticipantActorId">The person who booked: the platform actor, the only key a no-studio booking has.</param>
// PaidOnSiteAtUtc (#11577, D52-X43a): when the teacher marked the seat «оплачено» on the spot; null — not marked.
public sealed record VenuelessRosterEntryDto(BookingId BookingId, Guid ParticipantActorId, string Status, DateTimeOffset RequestedAtUtc, DateTimeOffset? PaidOnSiteAtUtc = null);

public sealed class GetVenuelessClassRosterHandler
{
    private readonly IBookingRepository _bookings;

    public GetVenuelessClassRosterHandler(IBookingRepository bookings) => _bookings = bookings;

    public async Task<IReadOnlyList<VenuelessRosterEntryDto>> HandleAsync(GetVenuelessClassRosterQuery query, CancellationToken cancellationToken)
    {
        var bookings = await _bookings.GetBySlotIdsAsync([query.SlotId], cancellationToken).ConfigureAwait(false);

        // A cancelled booking has left the class. A booking that carries a tenant belongs to a studio's hall and is that studio's to list, never this read's.
        return [.. bookings
            .Where(b => b.TenantIdOrNull is null && b.SubjectKind == BookingSubjectKind.PlatformActor && b.Status != BookingStatus.Cancelled)
            .OrderBy(b => b.RequestedAtUtc)
            .ThenBy(b => b.Id.Value)
            .Select(b => new VenuelessRosterEntryDto(b.Id, b.SubjectId, b.Status.ToString(), b.RequestedAtUtc, b.PaidOnSiteAtUtc))];
    }
}
