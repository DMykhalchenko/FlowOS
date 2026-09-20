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
    string? SectionId = null);
