// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Application.Queries;

/// <summary>
/// #7674 / DEC-355 — the Booking half of «a class + the registered»: who holds a seat, and who is queued, in
/// order. Names, payment and the viewer's role are NOT here: they live in CRM, Payments and Scheduling, which this
/// module cannot reach, so the Web layer composes them and decides which fields a viewer may see.
/// </summary>
public sealed record GetClassRosterQuery(TenantId TenantId, SlotId SlotId);

/// <param name="OtherActiveSlotIds">Every OTHER slot this client holds a non-cancelled booking on in this tenant —
/// the raw material of «вперше», which needs class start times only Scheduling knows.</param>
public sealed record ClassRosterEntryDto(
    BookingId BookingId,
    ClientId ClientId,
    string Status,
    DateTimeOffset RequestedAtUtc,
    IReadOnlyList<SlotId> OtherActiveSlotIds,
    // The membership the person was ADMITTED on (null = pay-per-class), as recorded on the booking.
    Guid? MembershipId,
    // First-touch utm_source of the person's arrival, already capped at capture (AttributionInfo.MaxFieldLength);
    // how the PERSON first arrived, not necessarily how they found this class.
    string? Source);

public sealed record ClassRosterDto(
    IReadOnlyList<ClassRosterEntryDto> Entries,
    IReadOnlyList<WaitlistDto> Queue);

public sealed class GetClassRosterHandler
{
    private readonly IBookingRepository _bookings;
    private readonly IWaitlistRepository _waitlist;

    public GetClassRosterHandler(IBookingRepository bookings, IWaitlistRepository waitlist)
    {
        _bookings = bookings;
        _waitlist = waitlist;
    }

    public async Task<ClassRosterDto> HandleAsync(GetClassRosterQuery query, CancellationToken cancellationToken)
    {
        var bookings = await _bookings
            .GetBySlotAsync(query.TenantId, query.SlotId, cancellationToken).ConfigureAwait(false);

        // A cancelled booking has left the class. A venue-less (actor-subject) booking has no tenant and is
        // not returned by the tenant-scoped read; the Subject check keeps that explicit.
        var live = bookings
            .Where(b => b.TenantIdOrNull == query.TenantId
                        && b.SubjectKind == BookingSubjectKind.Client
                        && b.Status != BookingStatus.Cancelled)
            .OrderBy(b => b.RequestedAtUtc)
            .ThenBy(b => b.Id.Value)
            .ToList();

        var others = await _bookings
            .GetActiveSlotIdsByClientsAsync(query.TenantId, live.Select(b => b.ClientId).ToList(), cancellationToken)
            .ConfigureAwait(false);

        var entries = live
            .Select(b => new ClassRosterEntryDto(
                b.Id,
                b.ClientId,
                b.Status.ToString(),
                b.RequestedAtUtc,
                others.TryGetValue(b.ClientId, out var slots) ? slots.Where(s => s != query.SlotId).ToList() : [],
                b.MembershipId,
                b.Attribution?.UtmSource))
            .ToList();

        var queue = await _waitlist
            .GetQueuedBySlotAsync(query.TenantId, query.SlotId, cancellationToken).ConfigureAwait(false);

        return new ClassRosterDto(entries, queue.Select(WaitlistDto.From).ToList());
    }
}
