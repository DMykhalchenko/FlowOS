// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.LearningPaths;

// Adapts a LearningPath to IEventFeedItem for FlowCard rendering in the «Шляхи» cell (#5243, epic #4900).
//
// A curriculum is a document with a lifecycle, not an event — the same shape ContentPageFeedItem already
// gives «Сторінки». What places the row on the axis is its STATUS: Draft is the thing the operator has
// yet to finish (above «зараз»), Published/Archived are the settled half (below, newest-updated first).
// See docs/ui/pages/me/feed/spec.md → «Шляхи».
//
// StatusLabel and StepCountLabel arrive already resolved: the raw LearningPathStatus.ToString() ("Draft")
// must not reach the UI (the same leak #2440 fixed for payment status, #2510 for content-page status),
// and the step count needs the Ukrainian three-form plural (ProfileMetaFormatter.Plural), which needs a
// localizer this record does not carry.
public sealed record LearningPathFeedItem(LearningPathListItemDto Path, string StatusLabel, string StepCountLabel) : IEventFeedItem
{
    public bool IsDraft => Path.Status == "Draft";

    Guid IFeedItem.Id => Path.Id;
    string IFeedItem.Title => Path.Title;
    DateTimeOffset IFeedItem.FeedTime => Path.UpdatedAt;
    string? IFeedItem.AccentElement => null;
    FeedItemKind IFeedItem.Kind => FeedItemKind.LearningPath;

    DateTimeOffset IEventFeedItem.StartUtc => Path.UpdatedAt;
    DateTimeOffset IEventFeedItem.EndUtc => Path.UpdatedAt;
    string? IEventFeedItem.InstructorName => null;
    string? IEventFeedItem.InstructorPhotoUrl => null;

    // #6848 — the path's STATUS is the coloured mark above the time (StatusSuffix + StatusTone), the same
    // right-column order as every other status-marked cell. The eyebrow tier is empty: the data carries no
    // author or studio worth a line of its own, and none is invented — the row reads title over step count,
    // two tiers, as «Сторінки» does. The detail line keeps the step count, what a studio needs to decide
    // "does this curriculum need attention" without opening it.
    string IEventFeedItem.StudioName => string.Empty;
    string? IEventFeedItem.Location => StepCountLabel;

    string? IEventFeedItem.StatusSuffix => StatusLabel;
    FeedStatusTone IEventFeedItem.StatusTone => Path.Status switch
    {
        "Published" => FeedStatusTone.Positive,
        "Draft" => FeedStatusTone.Warning,
        _ => FeedStatusTone.Neutral,
    };

    // #6323 — the detail line is not a place, so it is not drawn under a location pin.
    string IEventFeedItem.MetaIcon => "milestone-step";

    // #4046 / DEC-081 — the eyebrow names no entity, so the accent letter falls through to the plan title.
    bool IEventFeedItem.StudioNameIsEntityName => false;

    int IEventFeedItem.CapacityTotal => 0;
    int? IEventFeedItem.CapacityBooked => null;
    Guid? IEventFeedItem.BookingId => null;
}
