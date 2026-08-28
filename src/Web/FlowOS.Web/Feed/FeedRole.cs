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

    // «Тарифи» (#3731) — the sellable MembershipPlan catalog, distinct from Memberships above (the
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

    // #3183 — NOT a data cell. The single show-but-gate affordance: for a non-Pro studio, one ring cell
    // whose loader is always empty, so its §6a assist card IS the «Розблокувати Pro» upgrade prompt. Its
    // presence is the INVERSE of the Pro feature cells (Products/Orders/Achievements) — shown only when the
    // studio is NOT Pro (owner ruling 2026-07-21; per-feature cells stay absent, this one row replaces them).
    ProUpgrade,
}
