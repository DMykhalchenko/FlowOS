// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Leasing;

// #4646 — one host lease as a row in the landlord's «Оренда» cell. Its own kind, not a RentChargeFeedItem:
// a lease is a PERMISSION over a hall and a window, a rent charge is money already billed under one, and
// §6b's family law gives a row whose next-move differs (withdraw/end vs settle/waive) its own detail.
//
// Same no-time shape as MembershipPlanFeedItem (#3731): a lease has a WINDOW, not an instant, and neither
// end of it is the moment the lease "happens" — so HasTime is false, FlowCard renders no clock, and the
// window is written into the detail line. What orders the cell instead is ATTENTION: an unanswered
// proposal is the thing the studio has yet to see dealt with.
public sealed record HostLeaseFeedItem(HostLeaseDto Lease, DateTimeOffset NowUtc, StudioTime StudioTime, string? FaceRef = null) : IEventFeedItem
{
    public bool NeedsAttention => string.Equals(Lease.Status, "Proposed", StringComparison.Ordinal);

    public bool IsLive => string.Equals(Lease.Status, "Active", StringComparison.Ordinal);

    // The ordering key inside each attention half — the window's start, read directly rather than
    // through FeedTime, which is meaningless here by the HasTime rule above.
    public DateTimeOffset WindowStartUtc => Lease.EffectiveFromUtc;

    Guid IFeedItem.Id => Lease.Id;

    string IFeedItem.Title => string.IsNullOrEmpty(Lease.GranteeDisplayName)
        ? HostLeaseStateFormatter.GranteeFallback()
        : Lease.GranteeDisplayName;

    string? IFeedItem.AccentElement => null;
    FeedItemKind IFeedItem.Kind => FeedItemKind.Other;

    bool IFeedItem.HasTime => false;

    // Never rendered and never sorted on (HasTime is false); the interface still demands a value.
    DateTimeOffset IFeedItem.FeedTime => DateTimeOffset.UnixEpoch;
    DateTimeOffset IEventFeedItem.StartUtc => DateTimeOffset.UnixEpoch;
    DateTimeOffset IEventFeedItem.EndUtc => DateTimeOffset.UnixEpoch;

    string? IEventFeedItem.InstructorName => null;

    // #5698 — the row's subject is the GRANTEE; their face (Lease.GranteeActorId, resolved by
    // HostLeasesFeedSource) fills the person slot the title already names them in.
    string? IEventFeedItem.InstructorPhotoUrl => FaceRef;

    // The ctx eyebrow is the lease's STATE, not an entity — the title already names the grantee, and what
    // the studio scans this cell for is which offers are still unanswered.
    string IEventFeedItem.StudioName => HostLeaseStateFormatter.StatusLabel(Lease, NowUtc);

    // #4046 / DEC-081 — the eyebrow is a status word, so it must not drive the accent letter (every
    // «Пропозиція» row would otherwise wear the same one).
    bool IEventFeedItem.StudioNameIsEntityName => false;

    string? IEventFeedItem.Location =>
        $"{HostLeaseStateFormatter.Scope(Lease)} · {HostLeaseStateFormatter.Window(Lease, StudioTime)} · {HostLeaseStateFormatter.Rate(Lease)}";

    // #9033 — the FeedHostLeasesCreated board: the grantee is the name, the hall · window · rate are the detail, and where the lease stands is the word on the right.
    ListRowFacts? IEventFeedItem.ListRow => new(
        ((IFeedItem)this).Title,
        $"{HostLeaseStateFormatter.Scope(Lease)} · {HostLeaseStateFormatter.Window(Lease, StudioTime)} · {HostLeaseStateFormatter.Rate(Lease)}",
        HostLeaseStateFormatter.StatusLabel(Lease, NowUtc));

    // #6323 — the detail line is not a place, so it is not drawn under a location pin.
    string IEventFeedItem.MetaIcon => "room";

    int IEventFeedItem.CapacityTotal => 0;
    int? IEventFeedItem.CapacityBooked => null;
    Guid? IEventFeedItem.BookingId => null;
}
