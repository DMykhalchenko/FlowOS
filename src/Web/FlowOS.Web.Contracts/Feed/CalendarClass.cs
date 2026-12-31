// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.Web.Components.Shared;

namespace FlowOS.Web.Feed;

/// <summary>
/// One row of a person's calendar as plain data (#13874): what the calendar reads of any feed item, so a row of every source crosses the network in one shape.
/// A member of the item that the calendar does not read is not carried; <c>CalendarClassTests</c> names those, so a new one is a decision.
/// </summary>
public sealed record CalendarClass : IEventFeedItem
{
    public required Guid Id { get; init; }
    public required string Title { get; init; }
    public required FeedItemKind Kind { get; init; }
    public required DateTimeOffset FeedTime { get; init; }
    public required DateTimeOffset StartUtc { get; init; }
    public required DateTimeOffset EndUtc { get; init; }
    public required string StudioName { get; init; }
    public bool HasTime { get; init; } = true;
    public bool HasDiscipline { get; init; } = true;
    public string? AccentElement { get; init; }
    public string? InstructorName { get; init; }
    public string? InstructorPhotoUrl { get; init; }
    public string? Location { get; init; }
    public int CapacityTotal { get; init; }
    public int? CapacityBooked { get; init; }
    public Guid? BookingId { get; init; }
    public ViewerAttendanceMark ViewerPastMark { get; init; }
    public int? RunAttendedCount { get; init; }
    public string? DisciplineKey { get; init; }
    public string? SecondDisciplineKey { get; init; }
    public bool StudioNameIsEntityName { get; init; } = true;
    public BookingPaymentMark PaymentMark { get; init; }
    public long? PaymentDueKopecks { get; init; }
    public bool PayOnSiteOnly { get; init; }
    public DateTimeOffset? PayByUtc { get; init; }
    public int? ViewerQueuePlace { get; init; }
    public IReadOnlyList<string>? BookedChildren { get; init; }
    public bool BookedChildOnly { get; init; }
    public bool IsGuestInstructor { get; init; }
    public bool LeaderReplaced { get; init; }
    public bool SeekingReplacement { get; init; }
    public bool EyebrowIsRowData { get; init; }
    public bool IsIndividual { get; init; }
    public ClassFormat ClassFormat { get; init; } = ClassFormat.InPerson;
    public bool IsCancelled { get; init; }
    public bool IsDraft { get; init; }
    public DateTimeOffset? OriginalStartUtc { get; init; }
    public DateTimeOffset? ResumeAtUtc { get; init; }
    public bool IsMovedPending { get; init; }
    public bool IsInAlarm { get; init; }
    public int? QueueCount { get; init; }
    public CalendarEventSource CalendarSource { get; init; }
    public CalendarEventRole? CalendarRole { get; init; }

    /// <summary>The row is the question about a finished class («як пройшло?»), and this is the class it asks about; <see cref="Id"/> is then no class to open.</summary>
    public Guid? ReflectOn { get; init; }

    public static CalendarClass From(IEventFeedItem item, Guid? reflectOn = null) => new()
    {
        Id = item.Id,
        Title = item.Title,
        Kind = item.Kind,
        FeedTime = item.FeedTime,
        StartUtc = item.StartUtc,
        EndUtc = item.EndUtc,
        StudioName = item.StudioName,
        HasTime = item.HasTime,
        HasDiscipline = item.HasDiscipline,
        AccentElement = item.AccentElement,
        InstructorName = item.InstructorName,
        InstructorPhotoUrl = item.InstructorPhotoUrl,
        Location = item.Location,
        CapacityTotal = item.CapacityTotal,
        CapacityBooked = item.CapacityBooked,
        BookingId = item.BookingId,
        ViewerPastMark = item.ViewerPastMark,
        RunAttendedCount = item.RunAttendedCount,
        DisciplineKey = item.DisciplineKey,
        SecondDisciplineKey = item.SecondDisciplineKey,
        StudioNameIsEntityName = item.StudioNameIsEntityName,
        PaymentMark = item.PaymentMark,
        PaymentDueKopecks = item.PaymentDueKopecks,
        PayOnSiteOnly = item.PayOnSiteOnly,
        PayByUtc = item.PayByUtc,
        ViewerQueuePlace = item.ViewerQueuePlace,
        BookedChildren = item.BookedChildren,
        BookedChildOnly = item.BookedChildOnly,
        IsGuestInstructor = item.IsGuestInstructor,
        LeaderReplaced = item.LeaderReplaced,
        SeekingReplacement = item.SeekingReplacement,
        EyebrowIsRowData = item.EyebrowIsRowData,
        IsIndividual = item.IsIndividual,
        ClassFormat = item.ClassFormat,
        IsCancelled = item.IsCancelled,
        IsDraft = item.IsDraft,
        OriginalStartUtc = item.OriginalStartUtc,
        ResumeAtUtc = item.ResumeAtUtc,
        IsMovedPending = item.IsMovedPending,
        IsInAlarm = item.IsInAlarm,
        QueueCount = item.QueueCount,
        CalendarSource = item.CalendarSource,
        CalendarRole = item.CalendarRole,
        ReflectOn = reflectOn,
    };
}
