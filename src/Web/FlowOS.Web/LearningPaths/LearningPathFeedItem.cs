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

    // The row's context line carries the path's STATUS — identically to «Сторінки» (page-canon §6,
    // ContentPageFeedItem) — and the detail line its step count, the two things a studio needs to decide
    // "does this curriculum need attention" without opening it.
    string IEventFeedItem.StudioName => StatusLabel;
    string? IEventFeedItem.Location => StepCountLabel;

    // #6323 — the detail line is not a place, so it is not drawn under a location pin.
    string IEventFeedItem.MetaIcon => "milestone-step";

    // #4046 / DEC-081 — StudioName carries the path's STATE (draft / published / archived), not a name.
    bool IEventFeedItem.StudioNameIsEntityName => false;

    int IEventFeedItem.CapacityTotal => 0;
    int? IEventFeedItem.CapacityBooked => null;
    Guid? IEventFeedItem.BookingId => null;
}
