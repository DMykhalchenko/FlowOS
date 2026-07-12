namespace FlowOS.Web.Feed;

// Which facet a feed group belongs to. Drives both the loader binding and the create-sheet.
public enum FeedRole
{
    Student,
    Teacher,
    Host,
    NewStudents,
    Discover,
    Favorites,
    Spaces,
    Payments,
    Achievements,
    Content,
    Products,
    Notifications,
    Waitlist,
    Orders,
    Memberships,
    // #2543 — the studio's view of practitioners it might work with. A relationship feed of PEOPLE,
    // the host's own Discover: same law as the student's (§6c A), not a second one.
    Practitioners,
    Slots,
    Bookings,
}
