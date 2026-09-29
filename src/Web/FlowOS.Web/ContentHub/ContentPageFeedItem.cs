// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.ContentHub;

// Adapts a content page to IEventFeedItem for FlowCard rendering in the «Сторінки» cell (#2510).
//
// A page is NOT an event — it has no start and no end — so the time slots carry the only instant a page
// really has: when it was last touched (UpdatedAt). What places the row on the axis is its STATUS, the
// same way it does for «Оплати»: a draft is what the operator has yet to do, a published/archived page is
// settled. See FeedPage's Achievements/Content branches and docs/ui/pages/me/feed/spec.md.
//
// StatusLabel and PublicUrl arrive already resolved: the raw ContentPageStatus.ToString() ("Draft") must
// not reach the UI (the leak #2440 fixed for payment status), and the public URL needs the tenant slug,
// which lives in Platform — not in this module.
public sealed record ContentPageFeedItem(ContentPageListItemDto Page, string StatusLabel, string PublicUrl) : IEventFeedItem
{
    public bool IsDraft => Page.Status == nameof(Modules.ContentHub.Domain.Aggregates.ContentPageStatus.Draft);

    Guid IFeedItem.Id => Page.Id;
    string IFeedItem.Title => Page.Title;
    DateTimeOffset IFeedItem.FeedTime => Page.UpdatedAt;
    string? IFeedItem.AccentElement => null;
    bool IEventFeedItem.HasDiscipline => false;
    FeedItemKind IFeedItem.Kind => FeedItemKind.Content;

    DateTimeOffset IEventFeedItem.StartUtc => Page.UpdatedAt;
    DateTimeOffset IEventFeedItem.EndUtc => Page.UpdatedAt;
    string? IEventFeedItem.InstructorName => null;
    string? IEventFeedItem.InstructorPhotoUrl => null;

    // The row's context line carries the page's STATUS (the same slot reuse PaymentFeedItem makes), and
    // the detail line its public URL — the two things the retired list showed under each title.
    string IEventFeedItem.StudioName => StatusLabel;
    string? IEventFeedItem.Location => PublicUrl;

    // #6323 — the detail line is not a place, so it is not drawn under a location pin.
    string IEventFeedItem.MetaIcon => "link";

    // #4046 / DEC-081 — StudioName carries the page's STATE (draft / published / archived), not a name.
    bool IEventFeedItem.StudioNameIsEntityName => false;

    int IEventFeedItem.CapacityTotal => 0;
    int? IEventFeedItem.CapacityBooked => null;
    Guid? IEventFeedItem.BookingId => null;
}
