// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.Feed;

// #14125 — the page of a found row itself, for a host that has no filtered cell to lead to. Null = the row is worked with in its cell only: what a teacher leads and everything of a space.
internal static class FoundRowHref
{
    public static string? Of(CrossFeedHit hit, IEventFeedItem row, bool teachesOrHosts) => hit.GroupId switch
    {
        FeedGroupPolicy.EnrollmentsId => $"/me/feed?group={FeedGroupPolicy.EnrollmentsId}&item={row.Id}",
        // «Актуальне» of a teacher or a host is the classes they lead, which are not booked.
        FeedGroupPolicy.ActualId when row.Kind == FeedItemKind.Trust => $"/me/close/{row.Id}",
        FeedGroupPolicy.ActualId when row.Kind == FeedItemKind.Schedule && !teachesOrHosts => $"/me/event/{row.Id}",
        // The other view of «Обране» is the requests the person sent, not classes.
        FeedGroupPolicy.FavoritesId when hit.ViewId is null => row.PersonSlug switch
        {
            null => $"/me/event/{row.Id}",
            "" => null,
            var slug => $"/p/{slug}",
        },
        _ => null,
    };
}
