// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.Scheduling;

// Adapts a schedule slot to IEventFeedItem for FlowCard rendering in the «Заняття» cell (#2532).
//
// A class IS an event, so its time is its place: the ordinary «зараз» axis does the work, and STATUS does
// not move the row — it MARKS it. That matters most for a DRAFT: a draft class has a real time and is
// invisible in the feed today (the «Студія» cell shows only booking-open slots that have an instructor),
// so the studio cannot see the classes it has not opened yet. Here it can.
public sealed record SlotFeedItem(ScheduleSlotDto Slot, string StatusLabel, string? FaceRef = null) : IEventFeedItem
{
    public bool IsDraft => Slot.Status == nameof(Modules.Scheduling.Domain.Entities.ScheduleSlotStatus.Draft);
    public bool IsCancelled => Slot.Status == nameof(Modules.Scheduling.Domain.Entities.ScheduleSlotStatus.Cancelled);

    Guid IFeedItem.Id => Slot.Id;
    string IFeedItem.Title => Slot.Title;
    DateTimeOffset IFeedItem.FeedTime => Slot.StartUtc;
    string? IFeedItem.AccentElement => null;
    FeedItemKind IFeedItem.Kind => FeedItemKind.Schedule;

    DateTimeOffset IEventFeedItem.StartUtc => Slot.StartUtc;
    DateTimeOffset IEventFeedItem.EndUtc => Slot.EndUtc;

    // #5597 / canon §6c — the subject is a CLASS: a real interval that starts and ends, so "has it
    // happened yet" is a question this row has and the past-mark answers.
    bool IEventFeedItem.SubjectIsEventInTime => true;

    // #5698 — the row names a class, not its instructor; name and face both come from the roster join
    // GetTenantSlotsInWindowQueryHandler now does (Slot.InstructorDisplayName/InstructorActorId), face
    // resolved batched by SlotsFeedSource.
    string? IEventFeedItem.InstructorName => string.IsNullOrEmpty(Slot.InstructorDisplayName) ? null : Slot.InstructorDisplayName;
    string? IEventFeedItem.InstructorPhotoUrl => FaceRef;

    // The context line is the STATE of the class — draft, open, cancelled — which is exactly what the
    // studio cannot see anywhere else.
    string IEventFeedItem.StudioName => StatusLabel;
    string? IEventFeedItem.Location => null;

    // #4046 / DEC-081 — StudioName carries the class's STATE (draft / open / cancelled), not a name.
    bool IEventFeedItem.StudioNameIsEntityName => false;

    // #6767 — one seat, one participant: FlowCard marks the session instead of drawing a fill indicator.
    bool IEventFeedItem.IsIndividual => Slot.EventType == nameof(Modules.Scheduling.Domain.Entities.ScheduleEventType.Individual);

    // #7315 — the facts the one-line class row reads, straight off the slot (ScheduleSlotDto.Status / Format / OriginalStart / ResumeAtUtc).
    FlowOS.BuildingBlocks.Domain.Online.ClassFormat IEventFeedItem.ClassFormat => FlowOS.Web.Feed.FeedSlotMapper.ParseFormat(Slot.Format);
    bool IEventFeedItem.IsCancelled => Slot.Status == nameof(Modules.Scheduling.Domain.Entities.ScheduleSlotStatus.Cancelled);
    bool IEventFeedItem.IsDraft => Slot.Status == nameof(Modules.Scheduling.Domain.Entities.ScheduleSlotStatus.Draft);
    DateTimeOffset? IEventFeedItem.OriginalStartUtc => Slot.OriginalStart;
    DateTimeOffset? IEventFeedItem.ResumeAtUtc => Slot.ResumeAtUtc;
    bool IEventFeedItem.IsInAlarm => Slot.Status == nameof(Modules.Scheduling.Domain.Entities.ScheduleSlotStatus.Alarm);
    bool IEventFeedItem.IsMovedPending => Slot.Status == nameof(Modules.Scheduling.Domain.Entities.ScheduleSlotStatus.MovedPending);

    int IEventFeedItem.CapacityTotal => Slot.Capacity;
    int? IEventFeedItem.CapacityBooked => null;
    Guid? IEventFeedItem.BookingId => null;
}
