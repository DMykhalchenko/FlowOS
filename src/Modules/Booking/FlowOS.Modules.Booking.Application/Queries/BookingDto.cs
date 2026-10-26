// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Attribution;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Modules.Booking.Application.Queries;

public sealed record BookingDto(
    Guid Id,
    Guid ClientId,
    Guid SlotId,
    string Status,
    DateTimeOffset RequestedAtUtc,
    DateTimeOffset? ConfirmedAtUtc,
    DateTimeOffset? CancelledAtUtc,
    string? CancellationReasonCode,
    // #3120 — the membership this booking was made against, recorded at booking time (#3108). Projected
    // so consumption at seal can draw on the membership that ADMITTED the person, rather than resolving
    // one again at spend time: a client may hold several at once, so a re-resolve can legitimately pick a
    // different one than the booking did and spend the wrong person's visit. Null means pay-per-class.
    //
    // Confined to the Booking Application layer and to Web-layer clients rendered server-side — no
    // *Endpoints.cs returns BookingDto, so adding it opens no JSON field to any client.
    Guid? MembershipId = null,
    // #7256 — where the booking came from, for the sign-up list's own audience. The same confinement as
    // above applies: it must not become a field of any JSON response.
    AttributionInfo? Attribution = null,
    // #8065 — when the person went into the online room through FlowOS (Booking.OnlineJoinedAtUtc), so an occurrence
    // opened AFTER the join can still record the self-attestation the consumed OnlineJoined event had nowhere to land.
    // The same confinement as above applies.
    DateTimeOffset? OnlineJoinedAtUtc = null,
    // DEC-274 item 2 (#7474) — true only on the DTO a cancellation returns when it came after the window.
    bool CancelledWithoutRefund = false)
{
    public static BookingDto From(BookingAggregate b) => new(
        b.Id.Value,
        b.ClientId.Value,
        b.SlotId.Value,
        b.Status.ToString(),
        b.RequestedAtUtc,
        b.ConfirmedAtUtc,
        b.CancelledAtUtc,
        b.CancellationReasonCode,
        b.MembershipId,
        b.Attribution,
        b.OnlineJoinedAtUtc,
        b.CancelledWithoutRefund);
}
