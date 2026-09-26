// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.Feed;

// A runnable feed group: a descriptor bound to a load delegate over a [from, to) window.
public sealed record FeedGroup(
    string Id,
    string LabelKey,
    bool AllowsCreate,
    FeedRole Role,
    Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> Loader,
    string? SectionId = null,
    string? ViewId = null,
    IReadOnlyList<FeedGroup>? SubViews = null)
{
    // A cell carries a sub-view axis only when at least two of its sub-views were bound for this actor.
    public bool HasSubViews => SubViews is { Count: > 1 };

    // The sub-view a ?view= names, or the default (first) one — an unknown id falls back silently,
    // exactly as an unknown ?group= does (component-canon §6a-subview).
    public FeedGroup ResolveView(string? viewId) =>
        !HasSubViews ? this : SubViews!.FirstOrDefault(v => v.ViewId == viewId) ?? SubViews![0];
}
