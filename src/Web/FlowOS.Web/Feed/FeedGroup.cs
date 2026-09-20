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
    // §6a's other half: "label + count" (#5942). Null for every cell whose number would stand still —
    // a catalogue or a roster size — and §6a already says such a cell shows none. It is resolved WITHOUT
    // running Loader: a count that forced the cell's own read would trade the ring's legibility for the
    // feed's speed.
    int? Count = null);
