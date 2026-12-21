// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.LearningPaths;

// Adapts a StudentEnrollmentSummary to IEventFeedItem for FlowCard rendering in the «Навчання» cell
// (#5241/#5246, epic #4900). The row is the COMMITMENT (an enrollment), not the curriculum — one row per
// Enrollment, never per LearningPath (a student may hold more than one active enrollment at once, owner
// ruling 2026-09-06, docs/ui/pages/me/feed/spec.md → «Навчання»).
//
// Cross-tenant, unlike «Шляхи»'s single tenant: the eyebrow carries the STUDIO name rather than the
// enrollment status, because the axis (below) already conveys Active-vs-settled through row position, and
// which studio owns which curriculum is the one fact position cannot carry for a student enrolled at more
// than one — a genuinely varying value across rows, not the "constant eyebrow" §6 suppresses. The detail
// line carries the required-steps fraction (Enrollment.MarkStepComplete's own gate, IsRequired), never the
// raw step count, so this read and the domain's own "is this done" question never disagree.
// #6108 — SettledStatusLabel is the already-resolved status word for a Completed/Withdrawn row
// (Enrollment.Completed / Enrollment.Withdrawn, the same resx keys EnrollmentDetail's own hero pill
// uses), resolved by EnrollmentsFeedSource. Null for an Active row and unread in that case — this
// record stays localizer-free, the same contract ContentPageFeedItem.StatusLabel follows.
public sealed record EnrollmentFeedItem(StudentEnrollmentSummary Summary, string? SettledStatusLabel = null) : IEventFeedItem
{
    public bool IsActive => Summary.Status == "Active";

    Guid IFeedItem.Id => Summary.EnrollmentId;
    string IFeedItem.Title => Summary.LearningPathTitle;
    // The settled half sorts newest-first by CompletedAt (docs/ui/pages/me/feed/spec.md → «Навчання»); an
    // Active row has no CompletedAt yet, so it falls back to EnrolledAt. A Withdrawn row's own spec asks for
    // "the withdrawal event's own timestamp", which Enrollment does not persist anywhere queryable today
    // (Withdraw() raises EnrollmentWithdrawn but stores no WithdrawnAt field) — falls back to EnrolledAt
    // too, a known gap rather than a silent wrong answer, harmless until #5245 ships Withdraw and the first
    // withdrawn row can actually appear here.
    DateTimeOffset IFeedItem.FeedTime => Summary.CompletedAt ?? Summary.EnrolledAt;
    string? IFeedItem.AccentElement => null;
    FeedItemKind IFeedItem.Kind => FeedItemKind.Enrollment;

    DateTimeOffset IEventFeedItem.StartUtc => Summary.EnrolledAt;
    DateTimeOffset IEventFeedItem.EndUtc => Summary.CompletedAt ?? Summary.EnrolledAt;
    string? IEventFeedItem.InstructorName => null;
    string? IEventFeedItem.InstructorPhotoUrl => null;
    // #6306 — TenantName is null for a teacher-plan row (no tenant at all, IPlatformOwned): the eyebrow
    // is simply blank for that row, the same legitimate projection state component-canon §6a already
    // documents, not a placeholder like «Незалежний практик».
    string IEventFeedItem.StudioName => Summary.TenantName ?? string.Empty;
    string? IEventFeedItem.Location => RequiredFractionLabel;

    // #6323 — the detail line is not a place, so it is not drawn under a location pin.
    string IEventFeedItem.MetaIcon => "milestone-step";

    // #6108 — the eyebrow's main slot stays StudioName (cross-tenant, needed), so the settled word
    // renders in the row's RIGHT column instead (fc-status-label — never the eyebrow: a long studio
    // name truncates a trailing suffix off-screen, live-verified). IsActive carries none: unmarked default.
    string? IEventFeedItem.StatusSuffix => IsActive ? null : SettledStatusLabel;

    private string RequiredFractionLabel => $"{Summary.RequiredComplete}/{Summary.RequiredTotal}";

    int IEventFeedItem.CapacityTotal => 0;
    int? IEventFeedItem.CapacityBooked => null;
    Guid? IEventFeedItem.BookingId => null;
}
