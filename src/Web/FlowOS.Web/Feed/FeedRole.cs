// SPDX-License-Identifier: Apache-2.0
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

    // «Види абонементів» (#3731) — the sellable MembershipPlan catalog, distinct from Memberships above (the
    // memberships already issued from a plan).
    MembershipPlans,
    // #2543 — the studio's view of practitioners it might work with. A relationship feed of PEOPLE,
    // the host's own Discover: same law as the student's (§6c A), not a second one.
    Practitioners,
    Slots,
    Bookings,

    // «Клієнти» (#2540) — the studio's roster on the axis its clients finally have: when the
    // relationship began.
    Clients,

    // «Оренда» (#4646) — the host leases the studio has offered or granted: who may create events in
    // its halls, until when, at what rate. A PERMISSION, not money — deliberately not folded into
    // Payments beside the rent charges those leases go on to bill.
    HostLeases,

    // «Запити» (#5655) — the collaboration requests this practitioner SENT to studios and nobody has
    // answered yet. TEACHER only, and the mirror of HostLeases above rather than a copy of it: there a
    // studio offers its hall, here a practitioner asks for space. The requests sent TO a studio are
    // answered on its own instructor roster (DEC-129), not in anybody's feed.
    CollaborationRequests,

    // «Оренда приміщень» (#5953) — the same HostLease aggregate as HostLeases above, read from the GRANTEE's
    // end: which halls a studio has offered or granted to THIS practitioner. TEACHER only, and the
    // asymmetry it removes is the defect it was filed for — #5942 gave the studio's cell a badge counting
    // offers awaiting the grantee's answer, while the grantee had no cell, no badge and no notification.
    // ACTOR-scoped with no tenant guard, for «Запити»'s reason: a dependent teacher with no tenant of
    // their own is exactly who most needs to be told a venue offered them space.
    LeasedHalls,

    // «Інтерес» (#6236) — the session-interest signals students have sent THIS practitioner and not yet
    // answered, the third sub-view of «Бронювання» (owner ruling 2026-09-30). TEACHER only, ACTOR-scoped
    // with no tenant guard: `SessionInterestRequest` is platform-owned (DEC-011), so a practitioner with no
    // studio is exactly who most needs to see that a student asked for their time.
    SessionInterest,

    // «Інтерес» (#6237) — the STUDENT's own session-interest requests, every status, the second sub-view of
    // «Обране» (owner ruling 2026-09-30). The same aggregate SessionInterest reads from the practitioner's end,
    // and a different role because the rows, order, empty state and dock all differ.
    StudentInterest,

    // #3183's «Розблокувати Pro» show-but-gate ring cell was retired by #6490 (moved to FlowAccountMenu),
    // so this FeedRole member is gone too — nothing resolves it any more.

    // «Шляхи» (#5241/#5243) — the studio's authored learning paths (curricula). Both practitioner facets,
    // one tenant-scoped data source (LearningPath is ITenantOwned only, unlike Content Hub's dual source).
    LearningPaths,

    // «Навчання» (#5241/#5246) — the STUDENT's own enrollments in curricula, the mirror of LearningPaths
    // above from the other side: one row per Enrollment (the commitment), cross-tenant, student facet only.
    Enrollments,

    // «Довіра» (#6948) — the owner's own trust ledger, «Підсумок» sub-view: the overall direction and the
    // direction per counterpart role. TEACHER only, ACTOR-scoped, private (page-canon §5a: never public,
    // never a number). TIMELESS — see FeedDayMarkerRule — which is why the two sub-views are two roles:
    // the period scope and day markers are decided by role, and «Історія актів» below is dated.
    Trust,

    // «Довіра» → «Історія актів» (#6948) — every act that moved the owner's trust, newest first.
    TrustHistory,
}
