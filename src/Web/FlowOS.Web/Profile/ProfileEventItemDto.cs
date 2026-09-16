// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.Profile;

// A profile-hero event row (a student's attended class, or a practitioner/host's taught class),
// joined at the composition root from an Attendance occurrence ref + Scheduling event detail + the
// studio (tenant) name. Implements IEventFeedItem so it drops onto the shared feed row-law; HallName
// is profile-specific (the host list reads «зал · discipline» as context).
public sealed record ProfileEventItemDto(
    Guid SlotId,
    string Title,
    DateTimeOffset StartUtc,
    DateTimeOffset EndUtc,
    string StudioName,
    string InstructorDisplayName,
    string? HallName = null,
    int CapacityTotal = 0,
    int? CapacityBooked = null,
    string? InstructorPhotoUrl = null,
    string? StudioPhotoUrl = null,
    string? Location = null,
    Guid? BookingId = null,
    string? DisciplineElement = null) : IEventFeedItem
{
    Guid IFeedItem.Id => SlotId;
    DateTimeOffset IFeedItem.FeedTime => StartUtc;
    string? IFeedItem.AccentElement => DisciplineElement;
    FeedItemKind IFeedItem.Kind => FeedItemKind.Schedule;
    // #5597 / canon §6c — the subject is a CLASS: a real interval that starts and ends, so "has it
    // happened yet" is a question this row has and the past-mark answers.
    bool IEventFeedItem.SubjectIsEventInTime => true;
    string? IEventFeedItem.InstructorName => InstructorDisplayName;
}
