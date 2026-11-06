// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Leasing;

// #5953 — one host lease as a row in the GRANTEE's «Оренда приміщень» cell. The same aggregate
// HostLeaseFeedItem projects, read from the other end, and its own record rather than a flag on that one
// because the two rows name different subjects: there the essence is the grantee (the studio is looking at
// people it has offered space to), here it is the STUDIO (the practitioner is looking at venues that have
// offered them space). GetForGranteeAsync populates exactly that half of the DTO and leaves
// GranteeDisplayName empty — the grantee already knows their own name.
//
// Same no-time shape as HostLeaseFeedItem: a lease carries a WINDOW, and neither end of it is the moment
// the lease happens, so HasTime is false and the window is written into the detail line. ATTENTION orders
// the cell — an unanswered offer is what the practitioner owes an answer to.
public sealed record LeasedHallFeedItem(HostLeaseDto Lease, DateTimeOffset NowUtc, StudioTime StudioTime) : IEventFeedItem
{
    public bool NeedsAttention => string.Equals(Lease.Status, "Proposed", StringComparison.Ordinal);

    public bool IsLive => string.Equals(Lease.Status, "Active", StringComparison.Ordinal);

    // The ordering key inside each attention band — the window's start, read directly rather than through
    // FeedTime, which is meaningless here by the HasTime rule above.
    public DateTimeOffset WindowStartUtc => Lease.EffectiveFromUtc;

    Guid IFeedItem.Id => Lease.Id;

    string IFeedItem.Title => string.IsNullOrEmpty(Lease.StudioName)
        ? HostLeaseStateFormatter.StudioFallback()
        : Lease.StudioName;

    string? IFeedItem.AccentElement => null;
    FeedItemKind IFeedItem.Kind => FeedItemKind.Other;

    bool IFeedItem.HasTime => false;

    // Never rendered and never sorted on (HasTime is false); the interface still demands a value.
    DateTimeOffset IFeedItem.FeedTime => DateTimeOffset.UnixEpoch;
    DateTimeOffset IEventFeedItem.StartUtc => DateTimeOffset.UnixEpoch;
    DateTimeOffset IEventFeedItem.EndUtc => DateTimeOffset.UnixEpoch;

    string? IEventFeedItem.InstructorName => null;

    // No face: the row's subject is a STUDIO, and a studio is not a person — the person slot stays empty
    // rather than borrowing the practitioner's own avatar, which would make every row here wear the
    // reader's face.
    string? IEventFeedItem.InstructorPhotoUrl => null;

    // The ctx eyebrow is the lease's STATE, as in «Оренда»: the title already names the studio, and what
    // the practitioner scans this cell for is which offer is still waiting on them.
    string IEventFeedItem.StudioName => HostLeaseStateFormatter.StatusLabel(Lease, NowUtc);

    // #4046 / DEC-081 — the eyebrow is a status word, so it must not drive the accent letter.
    bool IEventFeedItem.StudioNameIsEntityName => false;

    string? IEventFeedItem.Location =>
        $"{HostLeaseStateFormatter.Scope(Lease)} · {HostLeaseStateFormatter.Until(Lease, StudioTime, NowUtc)} · {HostLeaseStateFormatter.Rate(Lease)}";

    // #9605 — the same shared row the studio's end draws (HostLeaseFeedItem, #9033; boards FeedStudiosLeases / DeskFeedStudiosLeases): a 34 px initial disc, the studio's name over the hall · window · rate, and where the offer stands as the word on the right.
    // The old card drew the initial inside an aura: no discipline, but the card derived an element from the name, and the letter shrank to a speck in a coloured halo — the «empty circle».
    ListRowFacts? IEventFeedItem.ListRow => new(
        ((IFeedItem)this).Title,
        ((IEventFeedItem)this).Location,
        HostLeaseStateFormatter.StatusLabel(Lease, NowUtc));

    // #6323 — the detail line is not a place, so it is not drawn under a location pin. The glyph is a calendar, not `room`: scope · until · rate is a window of time, and the `room` outline read as a plain rectangle at 12 px (#9605).
    string IEventFeedItem.MetaIcon => "calendar";

    int IEventFeedItem.CapacityTotal => 0;
    int? IEventFeedItem.CapacityBooked => null;
    Guid? IEventFeedItem.BookingId => null;
}
