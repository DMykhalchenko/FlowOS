// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Memberships.Application.Queries;

namespace FlowOS.Web.CRM;

public sealed record ClientCardModel(
    Guid Id,
    string FirstName,
    string LastName,
    string? Email,
    string? Phone,
    string Status,
    bool IsErased,
    // #2168 — the one fact the «Запросити як учня» key hangs on: a client with an account is already a
    // student here, and inviting them again is offering a door they are standing inside.
    bool IsLinked,
    // #4789 — verified/connected contact channels, resolved only when IsLinked (an unlinked client has no
    // FlowOSUser/PlatformActorId to check). IsPhoneVerified is null when the client has no phone at all
    // (nothing to verify) — distinct from false (has one, unconfirmed).
    bool IsEmailConfirmed,
    bool? IsPhoneVerified,
    bool IsTelegramConnected,
    string? PrivateNote,
    int TotalBookings,
    int ConfirmedBookings,
    DateTimeOffset? LastSeenAt,
    // #3802 — EVERY membership the client can draw on today, in the order consumption draws them (see
    // GetUsableMembershipsQuery). Not a single nullable: a client may legitimately hold several at one
    // studio, and collapsing them hid the others from the operator entirely. `ActiveMembership` below is a
    // convenience for "the one a booking would draw next" — the FIRST of this list, never a separate pick.
    IReadOnlyList<MembershipDto> UsableMemberships,
    IReadOnlyList<BookingDto> RecentActivity,
    // #6738 — the media ref of the client's face, resolved only when they have a linked account and a photo; null
    // keeps the letter circle.
    string? AvatarRef = null,
    // DEC-282 item 5 (D28-K9) — the phone was typed on the path «без облікового запису» and nothing proved it; the host's source block says so.
    bool IsPhoneUnconfirmed = false)
{
    /// <summary>
    /// #3802 — the membership a booking would actually draw from next, or null when the client holds none
    /// that are usable today (they pay per class). Derived, never chosen separately: it is the head of
    /// <see cref="UsableMemberships"/>, which is already in the module's consumption order. Computing it
    /// independently is what let the card name the LATEST-expiring membership while consumption drew the
    /// soonest-expiring one.
    /// </summary>
    public MembershipDto? ActiveMembership => UsableMemberships.Count > 0 ? UsableMemberships[0] : null;
}
