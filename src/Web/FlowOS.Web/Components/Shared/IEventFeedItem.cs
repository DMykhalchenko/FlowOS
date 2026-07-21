namespace FlowOS.Web.Components.Shared;

// Event-flavoured feed item. FeedTime = StartUtc; AccentElement = DisciplineElement.
public interface IEventFeedItem : IFeedItem
{
    DateTimeOffset StartUtc { get; }
    DateTimeOffset EndUtc { get; }
    string? InstructorName { get; }
    string? InstructorPhotoUrl { get; }
    string? StudioPhotoUrl { get; }
    string StudioName { get; }
    string? Location { get; }
    int CapacityTotal { get; }
    int? CapacityBooked { get; }
    Guid? BookingId { get; }

    // #3110 / canon §6c — the completed mark a PAST row carries, scoped to what the row is to the viewer.
    // Both default to "nothing to say" so the ~13 non-event implementers and every future/present row keep
    // the plain «Відбулося» with no change; only the two commitment projections that actually hold a sealed
    // occurrence override them, and they populate exactly one:
    //   • ViewerPastMark — the viewer's OWN participation on a class THEY booked (Attended/Missed), from the
    //     occurrence part keyed by their actor. Unknown → «Відбулося».
    //   • RunAttendedCount — the present-count on a class the viewer RUNS (host/instructor of their own
    //     tenant), the one case where the roster is the viewer's business. null → no count.
    // A viewer who neither booked nor runs the class reaches neither branch (their feed never carries the
    // occurrence), so "no attendance data unless you have standing" holds by construction, not by hiding.
    ViewerAttendanceMark ViewerPastMark => ViewerAttendanceMark.Unknown;
    int? RunAttendedCount => null;
}
