// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.Feed;

// Shared event-feed item for the role feeds (teacher own-schedule, host studio-schedule).
// The student feed keeps its own DTO; this one adapts the shared FeedSlotDto projection.
public sealed record FeedEventItemDto(
    Guid SlotId,
    string Title,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    string StudioName,
    string InstructorDisplayName,
    int CapacityTotal = 0,
    int? CapacityBooked = null,
    string? InstructorPhotoUrl = null,
    string? Location = null,
    Guid? BookingId = null,
    string? DisciplineElement = null,
    // #3110 — the past-row mark, populated only for PAST rows by the commitment projections that hold a
    // sealed occurrence. Exactly one is set: ViewerPastMark for a class the viewer booked,
    // RunAttendedCount for one they ran. Both default to "nothing to say" → plain «Відбулося».
    ViewerAttendanceMark PastMark = ViewerAttendanceMark.Unknown,
    int? AttendedCount = null,
    // #5622 — see IEventFeedItem.PaymentMark. Only StudentCommitmentFeedSource populates this today.
    BookingPaymentMark PaymentMark = BookingPaymentMark.None,
    // Which studio to call ClaimSlotAsync against — only «Простори» (#2322) items set this; every other
    // source leaves it null. Ad-hoc, concrete-type field rather than an IEventFeedItem member: formalising
    // a next-move contract on the interface is pending, ADR-level work (page-canon.md §7), not this task's
    // scope — FeedPage.razor reads it via an `is FeedEventItemDto` cast, the same pattern NewStudentFeedItem
    // already uses for its own kind-specific data.
    TenantId? StudioTenantId = null,
    // #6767 — see IEventFeedItem.IsIndividual.
    bool IsIndividual = false,
    // #6833 — see IEventFeedItem.SeriesMore.
    int SeriesMore = 0,
    // #8115 — see IEventFeedItem.DisciplineKey.
    string? DisciplineKey = null,
    // D49-D8 (#7669) — see IEventFeedItem.SecondDisciplineKey.
    string? SecondDisciplineKey = null,
    // #7315 — see IEventFeedItem.ClassFormat / OriginalStartUtc / ResumeAtUtc.
    FlowOS.BuildingBlocks.Domain.Online.ClassFormat Format = FlowOS.BuildingBlocks.Domain.Online.ClassFormat.InPerson,
    DateTimeOffset? OriginalStart = null,
    DateTimeOffset? ResumeAt = null,
    bool Cancelled = false,
    bool Draft = false,
    int? QueueCount = null,
    // #8150 — see IEventFeedItem.PaymentDueKopecks / PayByUtc.
    long? DueKopecks = null,
    DateTimeOffset? PayBy = null,
    // #8147 — see IEventFeedItem.ViewerQueuePlace.
    int? QueuePlace = null,
    // #8762 layer 9 — the person's own queue entry behind that row, so the row's «Вийти з черги» swipe can leave it.
    Guid? QueueEntryId = null,
    // #8163 / C7 — see IEventFeedItem.CalendarRole.
    CalendarEventRole? Role = null,
    // #7347 — see IEventFeedItem.IsMovedPending.
    bool MovedPending = false,
    // #12800 — see IEventFeedItem.PayOnSiteOnly.
    bool OnSiteOnly = false,
    // #8762 — the class is in an alarm now (ScheduleSlotStatus.Alarm); the strip of board ActualAlarm reads it. No row state of its own.
    bool InAlarm = false,
    // #8762 — the studio's address as one line (the student's own booking only), the destination of the strip's and the card's «Маршрут».
    string? StudioAddress = null,
    // #7362 — when the alarm of this class began (the space's banner reads it).
    DateTimeOffset? AlarmSince = null,
    // DEC-255 (#7432) — see IEventFeedItem.LeaderReplaced / SeekingReplacement.
    bool LeaderReplaced = false,
    bool SeekingReplacement = false,
    // #10378 — the SPACE the class is held in, wherever the row comes from: the yellow quiet line of an alarm nearby asks the platform about the space's oblast. Distinct from
    // StudioTenantId, which only «Простори» set and which means «which studio to claim against».
    Guid? SpaceId = null,
    // #13667 — see IEventFeedItem.BookedChildren / BookedChildOnly.
    IReadOnlyList<string>? BookedChildren = null,
    bool BookedChildOnly = false) : IEventFeedItem
{
    Guid IFeedItem.Id => SlotId;
    DateTimeOffset IFeedItem.FeedTime => StartUtc;
    string? IFeedItem.AccentElement => DisciplineElement;
    FeedItemKind IFeedItem.Kind => FeedItemKind.Schedule;
    string? IEventFeedItem.InstructorName => InstructorDisplayName;
    ViewerAttendanceMark IEventFeedItem.ViewerPastMark => PastMark;
    int? IEventFeedItem.RunAttendedCount => AttendedCount;
    string? IEventFeedItem.DisciplineKey => DisciplineKey;
    string? IEventFeedItem.SecondDisciplineKey => SecondDisciplineKey;
    FlowOS.BuildingBlocks.Domain.Online.ClassFormat IEventFeedItem.ClassFormat => Format;
    DateTimeOffset? IEventFeedItem.OriginalStartUtc => OriginalStart;
    DateTimeOffset? IEventFeedItem.ResumeAtUtc => ResumeAt;
    bool IEventFeedItem.IsInAlarm => InAlarm;
    bool IEventFeedItem.IsMovedPending => MovedPending;
    bool IEventFeedItem.IsCancelled => Cancelled;
    bool IEventFeedItem.IsDraft => Draft;
    int? IEventFeedItem.QueueCount => QueueCount;
    long? IEventFeedItem.PaymentDueKopecks => DueKopecks;
    bool IEventFeedItem.PayOnSiteOnly => OnSiteOnly;
    DateTimeOffset? IEventFeedItem.PayByUtc => PayBy;
    int? IEventFeedItem.ViewerQueuePlace => QueuePlace;
    Guid? IEventFeedItem.ViewerQueueEntryId => QueueEntryId;
    CalendarEventRole? IEventFeedItem.CalendarRole => Role;
    IReadOnlyList<string>? IEventFeedItem.BookedChildren => BookedChildren;
    bool IEventFeedItem.BookedChildOnly => BookedChildOnly;
}
