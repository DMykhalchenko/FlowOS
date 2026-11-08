// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.Scheduling;

// Adapts ScheduleSlotDto to IEventFeedItem for FlowCard rendering in the admin schedule list.
// StudioName carries the slot status as the card's context label — a humanized, localized label
// (#2023), not the raw enum name; the page resolves it via the localizer and passes it in.
// AccentElement is null until discipline info is attached to schedule slots.
public sealed record ScheduleSlotFeedItem(ScheduleSlotDto Slot, string StatusLabel, string? FaceRef = null) : IEventFeedItem
{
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

    // #5698 — same instructor identity/face shape as SlotFeedItem, sourced from the same
    // ScheduleSlotDto fields.
    string? IEventFeedItem.InstructorName => string.IsNullOrEmpty(Slot.InstructorDisplayName) ? null : Slot.InstructorDisplayName;
    string? IEventFeedItem.InstructorPhotoUrl => FaceRef;
    string IEventFeedItem.StudioName => StatusLabel;
    string? IEventFeedItem.Location => null;

    // #4046 / DEC-081 — StudioName carries the slot's STATE, not a name.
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
