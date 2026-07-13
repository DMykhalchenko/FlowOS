using FlowOS.Modules.Platform.Domain.Identity;

namespace FlowOS.Web.Feed;

// Resolves which feed groups an actor sees from their facet roles (claims). Pure — no I/O.
// Order: consumer feed first (Актуальне), then creator surfaces, then relationship feeds.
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
    public const string PractitionersId = "practitioners";
    public const string SlotsId = "slots";
    public const string BookingsId = "bookings";
    public const string ClientsId = "clients";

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

        // «Клієнти» — the studio's roster (#2540), replacing the retired /admin/crm screen. AllowsCreate:
        // a roster is the one management list where "add one" is a real, everyday next-move (a walk-in
        // signs up at the desk), and the create form already exists at /admin/crm/new.
        if (roles.Contains(FlowOSRoles.Teacher) || roles.Contains(FlowOSRoles.Host))
            groups.Add(new FeedGroupDescriptor(ClientsId, "Feed.GroupClients", AllowsCreate: true, FeedRole.Clients));

        return groups;
    }
}
