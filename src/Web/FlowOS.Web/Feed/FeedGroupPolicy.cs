// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Identity;

namespace FlowOS.Web.Feed;

// Resolves which feed groups an actor sees from their facet roles (claims). Pure — no I/O.
//
// Ordering law (#2902, ratified with owner): «Актуальне» is the fixed PHYSICAL CENTRE of the ring in
// every facet and the default active cell on entry; the remaining cells are ranked by operational
// frequency and laid out ALTERNATING sides outward from centre, so the highest-frequency cells become
// «Актуальне»'s immediate neighbours (one swipe each side) and frequency falls off symmetrically toward
// the wrap seam at the back. The order is a stable fan-out over an explicit per-facet rank list — never
// registration/fold order, which is what left «Актуальне» flanked by the last-folded admin cell and the
// host hunting for the heart of the feed every session (#2506→#2536). The rank lists differ per facet
// because a cell's frequency does (a host lives in Оплати/Клієнти, a teacher in Розклад/Нові учні); the
// ANCHOR LAW is identical in all three — Актуальне centred, frequency fanning outward.
public static class FeedGroupPolicy
{
    public const string ActualId = "actual";
    public const string DiscoverId = "discover";
    public const string ScheduleId = "schedule";
    public const string SpacesId = "spaces";
    public const string StudioId = "studio";
    public const string PaymentsId = "payments";
    public const string NewStudentsId = "new-students";
    public const string FavoritesId = "favorites";
    public const string AchievementsId = "achievements";
    public const string ContentId = "content";
    public const string ProductsId = "products";
    public const string NotificationsId = "notifications";
    public const string WaitlistId = "waitlist";
    public const string OrdersId = "orders";
    public const string MembershipsId = "memberships";
    public const string MembershipPlansId = "membership-plans";
    public const string PractitionersId = "practitioners";
    public const string SlotsId = "slots";
    public const string BookingsId = "bookings";
    public const string ClientsId = "clients";
    public const string HostLeasesId = "host-leases";
    public const string ProUpgradeId = "pro-upgrade";

    // The Pro-gated cell ids (#3181/#3182) — DefaultActiveFeedStore.GetGroupsAsync only binds these when
    // the tenant isProSubject, so on a non-Pro tenant they are simply absent from the resolved ring. Named
    // here, once, so a `?group=` deep link that names one of THESE (rather than an arbitrary unknown id)
    // can tell "gated" from "garbage" and fall back to the #3183 «Розблокувати Pro» cell instead of the
    // ring's default (#4325) — the next fold of a Pro-gated cell inherits the fallback by adding its id here.
    public static readonly IReadOnlySet<string> ProGatedIds = new HashSet<string> { ProductsId, OrdersId, AchievementsId };

    public static IReadOnlyList<FeedGroupDescriptor> Resolve(IReadOnlyCollection<string> roles)
    {
        var groups = new List<FeedGroupDescriptor>();

        if (roles.Contains(FlowOSRoles.Student))
        {
            groups.Add(new FeedGroupDescriptor(ActualId, "Feed.GroupActual", AllowsCreate: false, FeedRole.Student));
            // Discover = a ring feed-group of public open slots to explore (#1986), not a standalone page.
            // After Актуальне so the default active (index 0) stays «Актуальне» per component-canon §6a.
            groups.Add(new FeedGroupDescriptor(DiscoverId, "Feed.GroupDiscover", AllowsCreate: false, FeedRole.Discover));
            // «Обране» — one lens over everything the student follows: the followed teachers' AND followed
            // studios' upcoming public slots, merged and deduped (#2412 — consolidates the former separate
            // «Мої вчителі»/«Мої студії» lenses into a single Favorites feed).
            groups.Add(new FeedGroupDescriptor(FavoritesId, "Feed.GroupFavorites", AllowsCreate: false, FeedRole.Favorites));
        }

        if (roles.Contains(FlowOSRoles.Teacher))
        {
            groups.Add(new FeedGroupDescriptor(ScheduleId, "Feed.GroupSchedule", AllowsCreate: true, FeedRole.Teacher));
            // «Простори» — unclaimed open slots across active collaborations, «Зайняти» as next-move (#2322).
            groups.Add(new FeedGroupDescriptor(SpacesId, "Feed.GroupSpaces", AllowsCreate: false, FeedRole.Spaces));
            groups.Add(new FeedGroupDescriptor(NewStudentsId, "Feed.GroupNewStudents", AllowsCreate: false, FeedRole.NewStudents));
        }

        if (roles.Contains(FlowOSRoles.Host))
            groups.Add(new FeedGroupDescriptor(StudioId, "Feed.GroupStudio", AllowsCreate: true, FeedRole.Host));

        // «Оплати» — pending payments to collect, «Прийняти» as next-move (#2326). Both practitioner
        // facets can hold it (an independent teacher acting under their own tenant, or a studio-owning
        // host), so it's resolved once via a single OR conditional rather than duplicated inside each
        // facet block above — FeedPage's own ResolveRoles never actually mixes Teacher+Host in one call,
        // but FeedGroupPolicy.Resolve is a pure function callable with any role set (e.g. by a unit test
        // resolving every facet at once), so a per-block Add would yield two "payments" descriptors for
        // that combination. Only rendered when the actor has a resolvable tenant — see
        // DefaultActiveFeedStore.GetGroups's tenantId guard.
        if (roles.Contains(FlowOSRoles.Teacher) || roles.Contains(FlowOSRoles.Host))
            groups.Add(new FeedGroupDescriptor(PaymentsId, "Feed.GroupPayments", AllowsCreate: false, FeedRole.Payments));

        // «Досягнення» — the studio's achievement unlocks (#2506), replacing the retired /admin/gamification
        // screen. Tenant-scoped like «Оплати», and resolved through the same single OR conditional for the
        // same reason (a per-facet Add would emit two descriptors when both facets are resolved at once).
        // Read-only: no create, and no per-item next-move — an unlock is a fact, not a task.
        if (roles.Contains(FlowOSRoles.Teacher) || roles.Contains(FlowOSRoles.Host))
            groups.Add(new FeedGroupDescriptor(AchievementsId, "Feed.GroupAchievements", AllowsCreate: false, FeedRole.Achievements));

        // «Сторінки» — the studio's Content-Hub pages (#2510), replacing the retired /admin/content index.
        // Tenant-scoped like the two above, and resolved through the same single OR conditional. AllowsCreate
        // stays FALSE: the cell has its own create trigger routing to the editor FORM, rather than the
        // CreateMenu's event-creation sheet (page-canon §6 — a create surface is not folded).
        if (roles.Contains(FlowOSRoles.Teacher) || roles.Contains(FlowOSRoles.Host))
            groups.Add(new FeedGroupDescriptor(ContentId, "Feed.GroupContent", AllowsCreate: false, FeedRole.Content));

        // «Товари» — the studio's shop catalogue (#2512), replacing the retired /admin/shop/products screen.
        // AllowsCreate stays FALSE for the same reason as «Сторінки»: the cell's own create trigger routes to
        // the product FORM, not to the CreateMenu's event-creation sheet.
        if (roles.Contains(FlowOSRoles.Teacher) || roles.Contains(FlowOSRoles.Host))
            groups.Add(new FeedGroupDescriptor(ProductsId, "Feed.GroupProducts", AllowsCreate: false, FeedRole.Products));

        // «Сповіщення» — the studio's notification requests (#2514). HOST ONLY, unlike the three cells above:
        // the retired /admin/notifications page gated on FlowOSRoles.Host, and the fold must not quietly
        // widen who can see (or send) a studio's client notifications.
        if (roles.Contains(FlowOSRoles.Host))
            groups.Add(new FeedGroupDescriptor(NotificationsId, "Feed.GroupNotifications", AllowsCreate: false, FeedRole.Notifications));

        // «Черга» — the studio's waitlist (#2517), replacing the retired /admin/bookings/waitlist lookup
        // form. Both practitioner facets: a teacher running a full class needs to see who is waiting for it.
        if (roles.Contains(FlowOSRoles.Teacher) || roles.Contains(FlowOSRoles.Host))
            groups.Add(new FeedGroupDescriptor(WaitlistId, "Feed.GroupWaitlist", AllowsCreate: false, FeedRole.Waitlist));

        // «Замовлення» — the studio's shop orders (#2520), replacing the retired /admin/shop/orders screen.
        if (roles.Contains(FlowOSRoles.Teacher) || roles.Contains(FlowOSRoles.Host))
            groups.Add(new FeedGroupDescriptor(OrdersId, "Feed.GroupOrders", AllowsCreate: false, FeedRole.Orders));

        // «Абонементи» — the studio's memberships (#2529), replacing the retired /admin/memberships screen.
        if (roles.Contains(FlowOSRoles.Teacher) || roles.Contains(FlowOSRoles.Host))
            groups.Add(new FeedGroupDescriptor(MembershipsId, "Feed.GroupMemberships", AllowsCreate: false, FeedRole.Memberships));

        // «Тарифи» — the sellable MembershipPlan catalog (#3731), new (there was no admin screen to
        // retire). AllowsCreate stays FALSE for the same reason as «Товари»: the cell's own create trigger
        // routes to the plan FORM, not to the CreateMenu's event-creation sheet.
        if (roles.Contains(FlowOSRoles.Teacher) || roles.Contains(FlowOSRoles.Host))
            groups.Add(new FeedGroupDescriptor(MembershipPlansId, "Feed.GroupMembershipPlans", AllowsCreate: false, FeedRole.MembershipPlans));

        // «Практики» — the practitioners whose disciplines the studio welcomes (#2543), replacing the
        // retired /admin/practitioners browse. HOST ONLY, like «Сповіщення» and like the page it replaces:
        // a fold must not quietly widen who can see — or invite — on the studio's behalf.
        //
        // Scoped by the STUDIO's disciplines, not the viewer's own: a host looking for a teacher is asking
        // "who fits my studio", not "who fits me". It is the same relationship feed the student's Discover
        // is (§6c A) — people, not events, ordered by relevance and carrying no «зараз».
        if (roles.Contains(FlowOSRoles.Host))
            groups.Add(new FeedGroupDescriptor(PractitionersId, "Feed.GroupPractitioners", AllowsCreate: false, FeedRole.Practitioners));

        // «Заняття» — every class of the studio, ANY status (#2532), replacing the retired /admin/schedule
        // list. Distinct from «Студія»/«Розклад», which show only booking-open slots WITH an instructor: a
        // DRAFT class is invisible in those, and therefore invisible in the app entirely.
        if (roles.Contains(FlowOSRoles.Teacher) || roles.Contains(FlowOSRoles.Host))
            groups.Add(new FeedGroupDescriptor(SlotsId, "Feed.GroupSlots", AllowsCreate: false, FeedRole.Slots));

        // «Бронювання» — the studio's bookings (#2536), replacing the retired /admin/bookings screen.
        if (roles.Contains(FlowOSRoles.Teacher) || roles.Contains(FlowOSRoles.Host))
            groups.Add(new FeedGroupDescriptor(BookingsId, "Feed.GroupBookings", AllowsCreate: false, FeedRole.Bookings));

        // «Клієнти» — the studio's roster (#2540), replacing the retired /admin/crm screen. AllowsCreate is
        // FALSE (#3223): the feed's only create affordance is FeedPage's CreateMenu «Додати подію», whose
        // rows are hardwired to EVENT types (class/series/masterclass → /admin/schedule/new). There is no
        // client-create branch, so on a Clients roster the button offered «Заняття» — creating a CLASS from
        // the client list. A create affordance must open the thing its cell is about; this one never could,
        // so it is removed rather than left asserting an action it does not perform. (Adding a real "add
        // client" path — /admin/crm/new — is separate work, not this event-only menu.)
        if (roles.Contains(FlowOSRoles.Teacher) || roles.Contains(FlowOSRoles.Host))
            groups.Add(new FeedGroupDescriptor(ClientsId, "Feed.GroupClients", AllowsCreate: false, FeedRole.Clients));

        // «Оренда» (#4646) — the studio's host leases. HOST ONLY, like «Сповіщення» and «Практики»:
        // leasing out the venue's space is the studio's act, and a Teacher facet on the same tenant must
        // not acquire it silently. AllowsCreate stays FALSE for the same reason «Тарифи»/«Товари» keep it
        // false — the cell's own create trigger routes to the propose FORM, not to the CreateMenu's
        // event-creation sheet (a proposal takes four arguments; #3223).
        if (roles.Contains(FlowOSRoles.Host))
            groups.Add(new FeedGroupDescriptor(HostLeasesId, "Feed.GroupHostLeases", AllowsCreate: false, FeedRole.HostLeases));

        // #3183 — the show-but-gate affordance (owner ruling 2026-07-21). This descriptor is ALWAYS resolved
        // for a studio (Host); the store binds it ONLY for a non-Pro tenant (`!isProSubject`), the inverse of
        // the Pro feature cells. So a non-Pro studio's ring carries one «Розблокувати Pro» cell in place of
        // the absent Товари/Замовлення/Досягнення, and a Pro studio's ring never shows it. Resolve stays pure
        // (it does not know entitlement); the presence decision lives in DefaultActiveFeedStore.
        if (roles.Contains(FlowOSRoles.Host))
            groups.Add(new FeedGroupDescriptor(ProUpgradeId, "Feed.GroupProUpgrade", AllowsCreate: false, FeedRole.ProUpgrade));

        return ArrangeAroundCentre(groups, RankOrderFor(roles));
    }

    // Per-facet rank order (index = rank; index 0 is the centre anchor «Актуальне»). The sequence within a
    // tier is the deterministic, documented left/right consumption order the fan-out reads — NOT data-driven.
    // Roles never mix in production (ActiveFacetRoles.EffectiveRolesAsync yields Student + AT MOST one creator
    // facet), so Host wins over Teacher when a test resolves every facet at once (FeedGroupLabelTests); any
    // cell not named here is appended after the ranked ones in registration order rather than dropped.

    // Host lives in money and people first (Оплати/Клієнти), then the day's operational lists, then the
    // catalogue/settings-ish cells, then the consumer relationship feeds it shares with the student facet.
    private static readonly string[] HostRankOrder =
    [
        ActualId, PaymentsId, ClientsId, SlotsId, StudioId, BookingsId, WaitlistId,
        OrdersId, ProductsId, MembershipsId, MembershipPlansId, ContentId, NotificationsId, AchievementsId,
        PractitionersId, DiscoverId, FavoritesId,
        // #4646 — at the back edge, one place before «pro-upgrade», which stays last: a lease is
        // proposed occasionally, an upgrade nag is read never. Placed here rather than beside
        // «Практики» (its nearest neighbour by subject) so the fan-out shifts as little as possible —
        // but this is still an INSERTION, not the free append #3183 describes below: «pro-upgrade»
        // keeps its rank and flips arms, from the ring's right seam to its left. Both stay at the wrap
        // seam, which is ring-adjacent, so nothing moves in the reader's hands; every other cell keeps
        // its exact position. FeedGroupOrderTests pins the resulting sequence.
        HostLeasesId,
        // #3183 — LAST, deliberately: a persistent upgrade affordance is the lowest-frequency cell, so it
        // belongs at the ring's back edge (the wrap seam). Appending it (rather than inserting mid-list)
        // is also what keeps the fan-out stable — every existing cell keeps its exact position relative to
        // «Актуальне», and only this one cell is added at the seam. Present in the ring only for a non-Pro
        // studio (DefaultActiveFeedStore drops it otherwise), so a Pro studio's ring is byte-for-byte
        // unchanged from before #3183.
        ProUpgradeId,
    ];

    // Teacher lives in their own teaching first (Розклад/Нові учні/Простори), then the shared studio
    // operational cells, then the consumer relationship feeds. No Студія/Сповіщення/Практики (host-only).
    private static readonly string[] TeacherRankOrder =
    [
        ActualId, ScheduleId, NewStudentsId, SpacesId, PaymentsId, ClientsId, SlotsId,
        BookingsId, WaitlistId, OrdersId, ProductsId, MembershipsId, MembershipPlansId, ContentId,
        AchievementsId, DiscoverId, FavoritesId,
    ];

    // Student is three cells (ring == dock, #2903): Актуальне centred, Обране and Досліджуй one swipe each side.
    private static readonly string[] StudentRankOrder = [ActualId, FavoritesId, DiscoverId];

    private static string[] RankOrderFor(IReadOnlyCollection<string> roles) =>
        roles.Contains(FlowOSRoles.Host) ? HostRankOrder
        : roles.Contains(FlowOSRoles.Teacher) ? TeacherRankOrder
        : StudentRankOrder;

    // Sorts the resolved cells by their rank position, then fans them out from the centre anchor: the
    // rank-1 pair become the anchor's immediate neighbours (right then left), rank-2 the next ring out, and
    // so on — so «Актуальне» sits at the physical centre and one swipe each side reaches the busiest cells.
    // A cell absent from the rank list keeps a stable position after the ranked ones (registration order).
    private static IReadOnlyList<FeedGroupDescriptor> ArrangeAroundCentre(
        List<FeedGroupDescriptor> groups, string[] rankOrder)
    {
        int Rank(FeedGroupDescriptor d)
        {
            var i = Array.IndexOf(rankOrder, d.Id);
            return i < 0 ? rankOrder.Length + groups.IndexOf(d) : i;
        }

        var ranked = groups.OrderBy(Rank).ToList();
        if (ranked.Count <= 1)
            return ranked;

        // ranked[0] is the centre anchor; alternate the rest outward — odd rank index to the right side,
        // even to the left (reversed so the left side reads centre-outward too).
        var left = new List<FeedGroupDescriptor>();
        var right = new List<FeedGroupDescriptor>();
        for (var i = 1; i < ranked.Count; i++)
        {
            if (i % 2 == 1)
                right.Add(ranked[i]);
            else
                left.Add(ranked[i]);
        }
        left.Reverse();
        return [.. left, ranked[0], .. right];
    }
}
