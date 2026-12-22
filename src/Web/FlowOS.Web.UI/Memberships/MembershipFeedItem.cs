// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.Memberships;

// Adapts a membership to IEventFeedItem for FlowCard rendering in the «Абонементи» cell (#2529).
//
// The axis is NOT invented here: a membership has a ValidUntil — a real instant at which it runs out — so
// FeedTime IS that instant, and the cell answers "what is running out, and when". Still-valid memberships
// sit above «зараз» (their expiry is ahead); expired ones fall below, as history. No new mechanism.
public sealed record MembershipFeedItem(TenantMembershipView Membership, string ContextLine, string? FaceRef = null, string? ClientName = null, string? StateText = null) : IEventFeedItem
{
    // Active by status AND inside its term (#8655): a membership past ValidUntil still reads Active in the
    // store, because expiry is derived from the date and never written.
    public bool IsActive => Membership.Status == nameof(Modules.Memberships.Domain.Aggregates.MembershipStatus.Active)
        && !Membership.HasLapsed;

    // A membership with no visits left cannot be used — and nothing in its STATUS says so: it is not
    // expired (the date has not passed) and not suspended. An operator reading only the status would be
    // misled, so the row says it (#2529).
    public bool IsSpent => IsActive && !Membership.IsUnlimited && Membership.RemainingVisits <= 0;

    Guid IFeedItem.Id => Membership.MembershipId;
    string IFeedItem.Title => Membership.PlanName;
    DateTimeOffset IFeedItem.FeedTime => Membership.ValidUntil;
    string? IFeedItem.AccentElement => null;
    FeedItemKind IFeedItem.Kind => FeedItemKind.Membership;

    DateTimeOffset IEventFeedItem.StartUtc => Membership.ValidUntil;
    DateTimeOffset IEventFeedItem.EndUtc => Membership.ValidUntil;
    string? IEventFeedItem.InstructorName => null;

    // #5698 — the row's subject is the CLIENT whose membership it is; their face
    // (Membership.ClientActorId, resolved by MembershipsFeedSource) fills the person slot.
    string? IEventFeedItem.InstructorPhotoUrl => FaceRef;

    // Context = whose it is and where it stands (status, or "spent"); detail = what is left on it.
    string IEventFeedItem.StudioName => ContextLine;
    string? IEventFeedItem.Location => null;

    // #8757 — the ListRow board: the holder is the name, the plan and where it stands («Безлім», «залишилось 2», its status) are the detail. The source hands over both words; a row built
    // without them stays on the old card. No pill: the board's «Продовжити» needs a renew move the domain does not have yet (#7332, #7601), so the row asks for nothing.
    ListRowFacts? IEventFeedItem.ListRow => ClientName is null
        ? null
        : new(ClientName, ListRowFacts.JoinDetail(Membership.PlanName, StateText), null);

    int IEventFeedItem.CapacityTotal => 0;
    int? IEventFeedItem.CapacityBooked => null;
    Guid? IEventFeedItem.BookingId => null;
}
