// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Settings;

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
// because a cell's frequency does (a host lives in Оплати/Клієнти, a teacher in Розклад/Учні); the
// ANCHOR LAW is identical in all three — Актуальне centred, frequency fanning outward.
public static class FeedGroupPolicy
{
    public const string ActualId = "actual";
    public const string ScheduleId = "schedule";
    // Retired as a cell by #6295 — now the «Вільні» sub-view of «Розклад» (Teacher only). Kept only as an
    // alias key.
    public const string SpacesId = "spaces";
    public const string StudioId = "studio";
    public const string PaymentsId = "payments";
    public const string NewStudentsId = "new-students";
    public const string FavoritesId = "favorites";
    // Hidden as a cell (#6945, epic #6941) until the gamification model of #6274 lands: Resolve no longer
    // emits it and it is in no rank list, but the id stays as an alias key so a stale `?group=achievements`
    // deep link falls back to the ring's default instead of failing. Accrual for Pro tenants is untouched.
    public const string AchievementsId = "achievements";
    // Retired as a cell by #6954 — the «Сторінки» catalogue moved to the settings tree. Kept only as an
    // alias key so a stale `?group=content` deep link falls back to the ring default instead of failing.
    public const string ContentId = "content";
    // Retired as a cell by #6956 (epic #6941, page-canon §6 rule C: a catalogue of what a role OFFERS lives in
    // SETTINGS). The «Товари» catalogue moved to the `shop` settings category; the id stays only as the redirect
    // alias key below (RetiredCatalogSettingsRedirects → TryResolveCatalogSettingsRedirect).
    public const string ProductsId = "products";
    // Retired as a cell by #6268 — now the «Черга» sub-view of «Бронювання». Kept only as an alias key.
    public const string WaitlistId = "waitlist";
    public const string OrdersId = "orders";
    public const string MembershipsId = "memberships";
    // Retired as a cell by #6267, and as the «Види» sub-view by #6955 (the catalogue is «Простір → Абонементи» in
    // settings). Kept as an alias key: FeedPage turns it into a redirect to SettingsDeepLinks.MembershipPlansRoute.
    public const string MembershipPlansId = "membership-plans";
    public const string PractitionersId = "practitioners";
    // Retired as a cell by #6269 — now the «Чернетки»/«Усі» sub-views of «Розклад». Kept only as an alias key.
    public const string SlotsId = "slots";
    public const string BookingsId = "bookings";
    // Retired as a cell by #8500/#8329 (21c §2.2) — only the key of the redirect into «Вхідні» below.
    public const string RetiredNotificationsId = "notifications";
    public const string InboxRoute = "/me/notifications";
    public const string ClientsId = "clients";
    public const string HostLeasesId = "host-leases";
    // Retired as a cell by #6296 — now the «Запити» sub-view of «Студії». Kept only as an alias key.
    public const string CollaborationRequestsId = "collaboration-requests";
    // Retired as a cell by #6296 — now the «Оренда приміщень» sub-view of «Студії». Kept only as an alias key.
    public const string LeasedHallsId = "leased-halls";
    // «Студії» (#6296) — the merged parent: «Оренда приміщень» (offers awaiting this practitioner's answer)
    // and «Запити» (this practitioner's own unanswered requests), a same-JOB sub-view split rather than
    // Абонементи's same-subject one (component-canon §6a-subview).
    public const string StudioRelationsId = "studio-relations";
    public const string ProUpgradeId = "pro-upgrade";
    // Retired as a cell by #6954 — the «Плани навчання» catalogue moved to the settings tree. Kept only as
    // an alias key so a stale `?group=learning-paths` deep link falls back to the ring default.
    public const string LearningPathsId = "learning-paths";
    public const string EnrollmentsId = "enrollments";
    // «Довіра» (#6948, epic #6941) — the owner's private trust ledger. Teacher only; was the settings
    // category `trust` (#2323) until the unified settings tree (page-canon §5a) dropped it.
    public const string TrustId = "trust";

    // The Pro-gated cell ids (#3181/#3182) — DefaultActiveFeedStore.GetGroupsAsync only binds these when
    // the tenant isProSubject, so on a non-Pro tenant they are simply absent from the resolved ring. Named
    // here, once, so a `?group=` deep link that names one of THESE (rather than an arbitrary unknown id)
    // can tell "gated" from "garbage" and fall back to the #3183 «Розблокувати Pro» cell instead of the
    // ring's default (#4325) — the next fold of a Pro-gated cell inherits the fallback by adding its id here.
    public static readonly IReadOnlySet<string> ProGatedIds = new HashSet<string> { OrdersId };

    // ---- §6a-subview (#6263 Principle B) -------------------------------------------------------

    public const string ViewIssued = "issued";
    public const string ViewPlans = "plans";
    public const string ViewOpen = "open";
    public const string ViewDrafts = "drafts";
    public const string ViewAll = "all";
    // «Оплати» (#7354, D18-H4): «Від учнів · Оренда».
    public const string ViewStudents = "students";
    public const string ViewRent = "rent";
    public const string ViewActive = "active";
    public const string ViewWalking = "walking";
    public const string ViewNew = "new";
    public const string ViewGone = "gone";
    public const string ViewQueue = "queue";
    public const string ViewSpaces = "spaces";
    public const string ViewLeases = "leases";
    public const string ViewSent = "sent";
    public const string ViewInterest = "interest";
    public const string ViewFollows = "follows";
    public const string ViewSummary = "summary";
    public const string ViewHistory = "history";

    // A retired cell id → the parent cell(s) and sub-view that absorbed it. PERMANENT: old links, bookmarks
    // and redirect pages outlive the fold, so an entry is never removed (component-canon §6a-subview).
    // Resolved before the facet switch, so the facet that owns the parent is the one activated (#2479).
    //
    // More than one parent when the old cell served two facets under different parents (#6269: «Заняття»
    // folds into the Host's «Розклад» (`studio`) and the Teacher's «Розклад» (`schedule`)). The candidates
    // are in preference order; FeedPage takes the first one the actor can actually reach.
    private static readonly Dictionary<string, (string GroupId, string ViewId)[]> RetiredCellAliases = new()
    {
        [MembershipPlansId] = [(MembershipsId, ViewPlans)],
        [SlotsId] = [(StudioId, ViewAll), (ScheduleId, ViewAll)],
        [WaitlistId] = [(BookingsId, ViewQueue)],
        // #6295 (#6273 Q3, owner ruling 2026-09-26: «Це може бути фільтр») — «Простори» was Teacher-only,
        // never a Host cell, so a single parent, unlike #6269's two-facet SlotsId above.
        [SpacesId] = [(ScheduleId, ViewSpaces)],
        // #6296 (#6273 Q4, owner ruling 2026-09-26) — «Запити» and «Оренда приміщень» merge into «Студії».
        [CollaborationRequestsId] = [(StudioRelationsId, ViewSent)],
        [LeasedHallsId] = [(StudioRelationsId, ViewLeases)],
    };

    // Every cell and sub-view a requested ?group=/?view= pair may name, in preference order — the pair
    // itself when it is not a retired id.
    //
    // #8329 (21c §2.2): «Бронювання» and «Черга» left the HOST's ring — the bookings and the queue are seen in
    // the class's detail, reached from the Host's «Розклад» (`studio`). The Teacher keeps the cell, so the live
    // `bookings` id (and the `waitlist` alias) lists its own cell FIRST and the Host's «Розклад» second: a
    // Teacher lands on exactly what the link showed, a Host — whose ring no longer has it — on the schedule
    // rather than falling back to «Актуальне».
    public static IReadOnlyList<(string GroupId, string? ViewId)> ResolveAliasCandidates(string groupId, string? viewId) =>
        groupId == BookingsId
            ? [(BookingsId, viewId), (StudioId, ViewAll)]
            : RetiredCellAliases.TryGetValue(groupId, out var aliases)
                ? [.. aliases.Select(a => (a.GroupId, (string?)a.ViewId)),
                    .. aliases.Any(a => a.GroupId == BookingsId) ? new[] { (StudioId, (string?)ViewAll) } : []]
                : [(groupId, viewId)];

    // The preferred cell and sub-view a requested ?group=/?view= pair names.
    public static (string GroupId, string? ViewId) ResolveAlias(string groupId, string? viewId) =>
        ResolveAliasCandidates(groupId, viewId)[0];

    // ---- Catalogue → settings redirect (#6956, epic #6941) -------------------------------------
    //
    // page-canon §6 rule C: "a catalogue of what a role OFFERS lives in SETTINGS; an occurrence stays a feed
    // cell". When a catalogue cell is retired, its old `?group=<id>` deep link resolves to a `/settings?active=<id>`
    // redirect — the exact mirror of SettingsDeepLinks' RetiredTrustId/TrustCellRoute (#6948), which moved a
    // settings category the OTHER way, into the feed. #6956 is the first catalogue migration («Товари» → `shop`);
    // a later one adds its row here. PERMANENT: old links and bookmarks outlive the move, so an entry is never
    // removed. The id itself stays a const above only as this map's key.
    private static readonly Dictionary<string, string> RetiredCatalogSettingsRedirects = new()
    {
        [ProductsId] = SettingsTree.Shop,
    };

    // The settings `?active=` id a retired catalogue feed-group id redirects to, or false when the id is not a
    // retired catalogue. FeedPage calls this before it resolves the ring, so a `/me/feed?group=products` URL lands
    // on `/settings?active=shop` instead of falling through to «Актуальне».
    public static bool TryResolveCatalogSettingsRedirect(string? groupId, out string activeId)
    {
        if (groupId is not null && RetiredCatalogSettingsRedirects.TryGetValue(groupId, out var id))
        {
            activeId = id;
            return true;
        }

        activeId = string.Empty;
        return false;
    }

    // «Повідомлення» left the Host's ring (#8500) and what it showed is in «Вхідні» under the bell (D24, 21c §2.2):
    // `?group=notifications` lands there instead of falling through to «Актуальне». PERMANENT — old links
    // and bookmarks outlive the move.
    public static bool IsRetiredNotificationsGroup(string? groupId) => groupId == RetiredNotificationsId;

    // The «Відкриті» and «Усі» sub-view descriptors both «Розклад» cells carry, whatever sits between them
    // (§6a-subview) — shared so the two arrays below cannot drift on the Open/All shape independently.
    private static FeedGroupDescriptor OpenSubView(string parentId, FeedRole openRole) =>
        new(parentId, "Feed.ViewClassesOpen", AllowsCreate: true, openRole, ViewId: ViewOpen);

    private static FeedGroupDescriptor AllSubView(string parentId) =>
        new(parentId, "Feed.ViewClassesAll", AllowsCreate: false, FeedRole.Slots, ViewId: ViewAll);

    // «Відкриті · Чернетки · Усі» (#6269, owner ruling 2026-09-26) — the class sub-views Host's «Розклад»
    // carries. «Відкриті» is the parent's own role; «Чернетки» is the retired «Заняття» cell's
    // FeedRole.Slots filtered to Draft by the store. A cancelled class lives in «Усі» — no sub-view of its
    // own. Host's «Розклад» (`studio`) always gets this exact set — see TeacherScheduleSubViews below for
    // why Teacher's differs.
    private static FeedGroupDescriptor[] ClassSubViews(string parentId, FeedRole openRole) =>
    [
        OpenSubView(parentId, openRole),
        new(parentId, "Feed.ViewClassesDrafts", AllowsCreate: false, FeedRole.Slots, ViewId: ViewDrafts),
        AllSubView(parentId),
    ];

    // #6295 (#6273 Q3) — «Простори» folds into Teacher's «Розклад» as «Вільні», replacing the dedicated
    // «Чернетки» segment rather than sitting beside it as a fourth. Component-canon §6a-subview measured
    // the three-segment plate at 390px with zero slack (74–316px against a 378px right edge, #6382); a
    // fourth segment does not fit without redesigning the row, which the owner declined in favour of a
    // different grouping. «Чернетки» is not lost as DATA: `SlotFeedItem.StudioName` already puts a class's
    // Draft/Cancelled/Open status on every row (`SlotsFeedSource.cs` — "the status the studio cannot see
    // anywhere else"), so a draft is exactly as visible inside «Усі» as it was inside its own segment; only
    // the dedicated one-tap-to-drafts-only filter is dropped. «Вільні» carries the retired «Простори» cell's
    // own role (unclaimed open slots across active collaborations, «Зайняти» next-move, FeedRole.Spaces) —
    // bound by the SAME `case FeedRole.Spaces` branch DefaultActiveFeedStore already has for the standalone
    // cell, so no new store wiring is needed.
    private static FeedGroupDescriptor[] TeacherScheduleSubViews() =>
    [
        OpenSubView(ScheduleId, FeedRole.Teacher),
        new(ScheduleId, "Feed.ViewClassesSpaces", AllowsCreate: false, FeedRole.Spaces, ViewId: ViewSpaces),
        AllSubView(ScheduleId),
    ];

    public static IReadOnlyList<FeedGroupDescriptor> Resolve(IReadOnlyCollection<string> roles)
    {
        var groups = new List<FeedGroupDescriptor>();

        if (roles.Contains(FlowOSRoles.Student))
        {
            groups.Add(new FeedGroupDescriptor(ActualId, "Feed.GroupActual", AllowsCreate: false, FeedRole.Student));

            // #6136 — REVERSES #5246's "always also a student" placement. EnrollmentsId is
            // student-only-in-substance (the viewer's own in-progress curricula), and
            // #5246's premise — that Host/Teacher should read them too, since FlowOSRoles.Student is a
            // universal role every practitioner also carries — read to a live tester as student-only
            // content leaking into the Host/Teacher ring, not as a deliberate placement. Owner ruling
            // (2026-09-24): to actually learn in the product you switch to the Student facet, and
            // Host/Teacher's own discovery needs are already served by dedicated pages — «Практики»
            // (studio-scoped, #2543) for a host, and the studio-side/teacher-side search pages — so neither
            // cell belongs on a Host/Teacher ring at all. Gated on the pure-student facet only; a Host or
            // Teacher wearing their own hat no longer sees either cell.
            var isPureStudentFacet = !roles.Contains(FlowOSRoles.Teacher) && !roles.Contains(FlowOSRoles.Host);

            // «Обране» — one lens over everything the student follows: the followed teachers' AND followed
            // studios' upcoming public slots, merged and deduped (#2412 — consolidates the former separate
            // «Мої вчителі»/«Мої студії» lenses into a single Favorites feed).
            // Unaffected by #6136: this is a relationship lens, not learning-as-such, and the tester's
            // objection did not name it.
            //
            // #6237 (owner ruling 2026-09-30) — the student's own session-interest requests fold in as the second
            // sub-view, «Інтерес», so the ring gains no cell. «Підписки» is the cell's existing content under a
            // name that is not «Обране» twice; it stays the DEFAULT (first) view, so an existing `?group=favorites`
            // link lands where it always did. Neither segment carries a create trigger: a request is sent from a
            // practitioner's card (#6292), not from here.
            groups.Add(new FeedGroupDescriptor(FavoritesId, "Feed.GroupFavorites", AllowsCreate: false, FeedRole.Favorites,
                SubViews:
                [
                    new(FavoritesId, "Feed.ViewFavoritesFollows", AllowsCreate: false, FeedRole.Favorites, ViewId: ViewFollows),
                    new(FavoritesId, "Feed.ViewFavoritesInterest", AllowsCreate: false, FeedRole.StudentInterest, ViewId: ViewInterest),
                ]));

            if (isPureStudentFacet)
            {
                // «Навчання» (#5241/#5246, narrowed by #6136) — the curricula this student is enrolled in,
                // cross-tenant. No create trigger: where a student enrols FROM is a genuinely separate,
                // not-yet-specced discovery question (docs/ui/pages/me/feed/spec.md → «Навчання»,
                // Discrepancies) — this cell only ever shows enrollments that already exist.
                groups.Add(new FeedGroupDescriptor(EnrollmentsId, "Feed.GroupEnrollments", AllowsCreate: false, FeedRole.Enrollments));
            }
        }

        if (roles.Contains(FlowOSRoles.Teacher))
        {
            // #6269 — «Заняття» folds in as sub-views (component-canon §6a-subview): «Відкриті» is this cell's
            // own set (the teacher's led, booking-open classes, actor-scoped); «Усі» is the classes of the
            // teacher's OWN tenant, exactly what «Заняття» showed a teacher — so a teacher with no tenant
            // binds only «Відкриті» and gets no axis at all (FeedGroup.HasSubViews).
            // #6295 — «Простори» (originally #2322, unclaimed open slots across active collaborations,
            // «Зайняти» as next-move) is no longer a sibling cell here: it is the «Вільні» sub-view
            // TeacherScheduleSubViews adds in place of the dedicated «Чернетки» segment (see that method's
            // comment for why). Unlike «Чернетки»/«Усі», «Вільні» does not need a tenant — a teacher with no
            // studio of their own still has active collaborations to claim from — so it binds regardless of
            // FeedGroup.HasSubViews' tenant gate; DefaultActiveFeedStore's per-descriptor Role switch already
            // handles that per sub-view.
            groups.Add(new FeedGroupDescriptor(ScheduleId, "Feed.GroupSchedule", AllowsCreate: true, FeedRole.Teacher,
                SubViews: TeacherScheduleSubViews()));
            // «Учні» — withheld from #4908 (2026-09-01) until #4953. It is un-withheld now:
            // AddEventParticipantToClientBaseHandler got its caller in #5160 (2026-09-06, the booking
            // path — DEC-119), and #4953 gave EstablishTeacherEdgeHandler/SeverTeacherEdgeHandler their
            // own caller (TeacherStudentEdgeClient, the named-exception path for a relationship formed
            // outside any booking — DEC-123 point 2). Both recorded writers to
            // relationships.teacher_student_edges are reachable, so the cell is no longer structurally
            // empty for every teacher (#3181's "absent rather than present-and-empty" rule no longer
            // applies — this is a real, populatable roster now). GetStudentsForTeacherHandler is a
            // separate, unrelated query (the full unbounded roster, no DTO enrichment) — it does NOT
            // feed this cell; NewStudentsFeedSource/GetNewStudentsForTeacherHandler (Take=20,
            // DTO-enriched) is unchanged and still does.
            groups.Add(new FeedGroupDescriptor(NewStudentsId, "Feed.GroupNewStudents", AllowsCreate: false, FeedRole.NewStudents));

            // «Студії» (#6296, epic #6263 Principle B, owner ruling on #6273 Q4, 2026-09-26) — merges
            // «Запити» (#5655) and «Оренда приміщень» (#5953): both are a permission being asked for, asked
            // for from opposite sides of two DIFFERENT aggregates (Practitioner.StudioCollaboration vs
            // Leasing.HostLease) — a same-JOB sub-view split, not the same-subject split «Абонементи»
            // uses (component-canon §6a-subview). TEACHER ONLY, for both sub-views' original reasons: a
            // request sent TO a studio is answered on its instructor roster (GetPendingRequestsByTenantAsync,
            // DEC-129) and only the sender may withdraw it (StudioCollaboration.Withdraw → RequireInitiator);
            // a Host facet already has «Оренда» for the leases it grants, and holding both ends of one
            // negotiation in one ring leaves the reader unable to tell which side of it they are on.
            // Default sub-view is «Оренда приміщень» (leases): it carries the operational next-move
            // (accept/decline) and the only badge of the two; «Запити» is withdraw-only, waiting on
            // someone else. AllowsCreate is false on both — neither side has a create trigger: sending a
            // request needs the find-space SEARCH surface (the cell's assist card, not a create sheet),
            // and proposing a lease is the LANDLORD's act (DEC-032: a practitioner may not self-grant).
            groups.Add(new FeedGroupDescriptor(StudioRelationsId, "Feed.GroupStudioRelations", AllowsCreate: false, FeedRole.LeasedHalls,
                SubViews:
                [
                    new(StudioRelationsId, "Feed.ViewStudioRelationsLeases", AllowsCreate: false, FeedRole.LeasedHalls, ViewId: ViewLeases),
                    new(StudioRelationsId, "Feed.ViewStudioRelationsSent", AllowsCreate: false, FeedRole.CollaborationRequests, ViewId: ViewSent),
                ]));

            // «Довіра» (#6948, epic #6941; spec `pages/me/feed/spec.md` → «Довіра») — the owner's private ledger,
            // read here instead of configured in settings (#2323 reversed). TEACHER only and ACTOR-scoped with no
            // tenant guard: a dependent teacher with no studio has a ledger too. A same-SUBJECT sub-view split —
            // one ledger, read as its summary and as the acts behind it — and two roles rather than one because
            // «Підсумок» is timeless (no period key, no day markers) while «Історія актів» is dated, and that
            // gate is decided by role. AllowsCreate is false on both: the rows are facts, and opening the
            // ledger is the empty state's own assist row, not a create trigger.
            groups.Add(new FeedGroupDescriptor(TrustId, "Feed.GroupTrust", AllowsCreate: false, FeedRole.Trust,
                SubViews:
                [
                    new(TrustId, "Feed.ViewTrustSummary", AllowsCreate: false, FeedRole.Trust, ViewId: ViewSummary),
                    new(TrustId, "Feed.ViewTrustHistory", AllowsCreate: false, FeedRole.TrustHistory, ViewId: ViewHistory),
                ]));
        }

        if (roles.Contains(FlowOSRoles.Host))
            // #6269 — labelled «Розклад» now (the owner's sketch; Feed.GroupStudio's text), with «Заняття» folded
            // in as sub-views: «Відкриті» is this cell's own booking-open set, «Чернетки»/«Усі» the studio's
            // classes by status (component-canon §6a-subview).
            groups.Add(new FeedGroupDescriptor(StudioId, "Feed.GroupStudio", AllowsCreate: true, FeedRole.Host,
                SubViews: ClassSubViews(StudioId, FeedRole.Host)));

        // «Оплати» — pending payments to collect, «Прийняти» as next-move (#2326). Both practitioner
        // facets hold it (the owner ruled it facet-oriented on the #6273 audit), so it's resolved once
        // via a single OR conditional rather than duplicated inside each facet block above — FeedPage's
        // own ResolveRoles never actually mixes Teacher+Host in one call, but FeedGroupPolicy.Resolve is
        // a pure function callable with any role set (e.g. by a unit test resolving every facet at
        // once), so a per-block Add would yield two "payments" descriptors for that combination.
        // WHOSE money it shows differs by facet (#6293): Host reads the tenant-scoped IHostPaymentClient
        // (DefaultActiveFeedStore's tenantId guard, unchanged), Teacher reads the payee-scoped
        // ITeacherPaymentClient with NO tenant guard — a hoteling teacher's rows span every studio
        // they've taught at, not the one (if any) this page's ambient tenantId names.
        // #7354 (D15-S1, D18-H4) — «Від учнів · Оренда» is the HOST's switch inside the cell: rent is the studio's money as a landlord. A Teacher's own cell has one view.
        if (roles.Contains(FlowOSRoles.Teacher) || roles.Contains(FlowOSRoles.Host))
            groups.Add(new FeedGroupDescriptor(PaymentsId, "Feed.GroupPayments", AllowsCreate: false, FeedRole.Payments,
                SubViews: roles.Contains(FlowOSRoles.Host)
                    ?
                    [
                        new(PaymentsId, "Feed.ViewPaymentsStudents", AllowsCreate: false, FeedRole.Payments, ViewId: ViewStudents),
                        new(PaymentsId, "Feed.ViewPaymentsRent", AllowsCreate: false, FeedRole.RentLedger, ViewId: ViewRent),
                    ]
                    : null));

        // «Досягнення» is hidden until the gamification model of #6274 (#6945): no descriptor is emitted.

        // «Сторінки» and «Шляхи» emit no descriptor: both catalogues moved OUT of the feed into the settings
        // tree (#6954, epic #6941 — a catalogue of what a role offers lives in settings, an event stays in
        // the feed). Викладач → Сторінки/Плани навчання and Простір → Сторінки студії own them now; a stale
        // `?group=content`/`?group=learning-paths` falls back to the ring default via the kept alias ids.

        // «Товари» — RETIRED as a feed cell by #6956 (epic #6941, page-canon §6 rule C): the shop catalogue of
        // what the studio OFFERS now lives in the `shop` settings category, not a feed cell. No descriptor is
        // emitted; a stale `?group=products` deep link is redirected to `/settings?active=shop`
        // (TryResolveCatalogSettingsRedirect, honoured by FeedPage before the ring resolves). «Замовлення» below
        // STAYS a feed cell — an order is an occurrence, not a catalogue.

        // «Повідомлення» — the studio's notification requests — RETIRED as a feed cell (#8500, owner ruling 25.10): what
        // arrives is in the bell, what was sent to whom for a class is in the class detail.

        // «Замовлення» — the studio's shop orders (#2520), replacing the retired /admin/shop/orders screen.
        // HOST ONLY since #6299.
        if (roles.Contains(FlowOSRoles.Host))
            groups.Add(new FeedGroupDescriptor(OrdersId, "Feed.GroupOrders", AllowsCreate: false, FeedRole.Orders));

        // «Абонементи» — the studio's memberships (#2529), replacing the retired /admin/memberships screen.
        // The sellable MembershipPlan catalogue was the second SUB-VIEW here (#6267) until #6955 moved it to settings
        // («Простір → Абонементи»): what the studio OFFERS is a catalogue and lives in settings, what it ISSUED is a
        // record and stays here. HOST ONLY since #6299.
        if (roles.Contains(FlowOSRoles.Host))
            groups.Add(new FeedGroupDescriptor(MembershipsId, "Feed.GroupMemberships", AllowsCreate: false, FeedRole.Memberships));

        // «Практики» — the practitioners whose disciplines the studio welcomes (#2543), replacing the
        // retired /admin/practitioners browse. HOST ONLY, like «Повідомлення» and like the page it replaces:
        // a fold must not quietly widen who can see — or invite — on the studio's behalf.
        //
        // Scoped by the STUDIO's disciplines, not the viewer's own: a host looking for a teacher is asking
        // "who fits my studio", not "who fits me". It is the same relationship feed the student's Discover
        // is (§6c A) — people, not events, ordered by relevance and carrying no «зараз».
        if (roles.Contains(FlowOSRoles.Host))
            groups.Add(new FeedGroupDescriptor(PractitionersId, "Feed.GroupPractitioners", AllowsCreate: false, FeedRole.Practitioners));

        // «Бронювання» — TEACHER only since #8329 (owner ruling 2026-10-22, 21c §2.2): the host's cells are
        // «Оплати · Розклад · Абонементи», and the studio's bookings and queue are seen in the class's detail
        // («Записані», «Ще N · Черга N»). The Teacher keeps the cell, with «Черга» as its second sub-view
        // (#6268, component-canon §6a-subview) and «Інтерес» (#6236, owner ruling 2026-09-30) as the third:
        // a student asks a PERSON for a session that has no slot yet, and carries no tenant guard (see
        // FeedRole.SessionInterest).
        if (roles.Contains(FlowOSRoles.Teacher))
        {
            groups.Add(new FeedGroupDescriptor(BookingsId, "Feed.GroupBookings", AllowsCreate: false, FeedRole.Bookings,
                SubViews:
                [
                    new(BookingsId, "Feed.ViewBookingsAll", AllowsCreate: false, FeedRole.Bookings, ViewId: ViewAll),
                    new(BookingsId, "Feed.ViewBookingsQueue", AllowsCreate: false, FeedRole.Waitlist, ViewId: ViewQueue),
                    new(BookingsId, "Feed.ViewBookingsInterest", AllowsCreate: false, FeedRole.SessionInterest, ViewId: ViewInterest),
                ]));
        }

        // «Клієнти» — the studio's roster (#2540), replacing the retired /admin/crm screen. AllowsCreate is
        // FALSE (#3223): the feed's only create affordance is FeedPage's CreateMenu «Додати подію», whose
        // rows are hardwired to EVENT types (class/series/masterclass → /admin/schedule/new). There is no
        // client-create branch, so on a Clients roster the button offered «Заняття» — creating a CLASS from
        // the client list. A create affordance must open the thing its cell is about; this one never could,
        // so it is removed rather than left asserting an action it does not perform. (Adding a real "add
        // client" path — /admin/crm/new — is separate work, not this event-only menu.)
        //
        // HOST ONLY since #6299 (owner ruling on the #6273 audit, 2026-09-26), together with «Товари»,
        // «Замовлення» and «Абонементи»: all four are studio business, not a teacher's job. A Teacher facet
        // only ever bound them for a studio owner wearing the Teacher hat (a tenant is provisioned together
        // with the Host role, AccountEndpoints), where they ran the same studio-wide query as that owner's
        // own Host facet — so nothing becomes unreachable, and a `?group=` for one of them switches to Host.
        if (roles.Contains(FlowOSRoles.Host))
            groups.Add(new FeedGroupDescriptor(ClientsId, "Feed.GroupClients", AllowsCreate: false, FeedRole.Clients,
                SubViews:
                [
                    // #8286 — «Ходять | Нові | Зникли | Усі» by attendance over 30 days (DEC-277 D27-S3, board DeskStudents);
                    // it replaced #6596's «Активні | Усі». A client with no visit, a deactivated or a blocked one is found under «Усі».
                    new(ClientsId, "Feed.ViewClientsWalking", AllowsCreate: false, FeedRole.Clients, ViewId: ViewWalking),
                    new(ClientsId, "Feed.ViewClientsNew", AllowsCreate: false, FeedRole.Clients, ViewId: ViewNew),
                    new(ClientsId, "Feed.ViewClientsGone", AllowsCreate: false, FeedRole.Clients, ViewId: ViewGone),
                    new(ClientsId, "Feed.ViewClientsAll", AllowsCreate: false, FeedRole.Clients, ViewId: ViewAll),
                ]));

        // «Оренда» (#4646) — the studio's host leases. HOST ONLY, like «Повідомлення» and «Практики»:
        // leasing out the venue's space is the studio's act, and a Teacher facet on the same tenant must
        // not acquire it silently. AllowsCreate stays FALSE for the same reason «Види абонементів»/«Товари» keep it
        // false — the cell's own create trigger routes to the propose FORM, not to the CreateMenu's
        // event-creation sheet (a proposal takes four arguments; #3223).
        if (roles.Contains(FlowOSRoles.Host))
            groups.Add(new FeedGroupDescriptor(HostLeasesId, "Feed.GroupHostLeases", AllowsCreate: false, FeedRole.HostLeases));

        // #3183 retired this cell (#6490, owner: «убрать кнопку Pro и разместить в три ряда» — the tile
        // read as clutter in the packed grid). «Розблокувати Pro» is no longer a ring/grid cell at all;
        // it moved to FlowAccountMenu, a plain nav item under «Налаштування» (MainLayout.BuildFacetsAsync
        // resolves `ProUpgradeHref` from ISubscriptionBillingClient the same way, gated the same way:
        // Host facet, tenant present, not GrantsPro). A stale `?group=pro-upgrade` deep link (or one to a
        // Pro-gated cell, previously explained by this cell's assist card) now falls through to the
        // ordinary default («Актуальне») via FeedPage's existing `requestedCell ?? defaultGroup` chain —
        // a graceful degradation, not a crash, and the accepted trade-off of the move.

        // PROVISIONAL. Resolve emits every descriptor a facet COULD have; the store then drops the ones
        // whose tenant/Pro guard fails, so the set that reaches the ring is a subset of this one. The order
        // does not depend on which cells survive (it is a fan-out over the rank list), but Arrange is re-run
        // over the surviving set in the store so a dropped cell never leaves a gap in the fan.
        return [.. Arrange([.. groups.Select(g => g.Id)], roles).Select(id => groups.First(g => g.Id == id))];
    }

    // Arrange(ids, roles) — the ring order for the cells that ACTUALLY EXIST: one flat ring, «Актуальне»
    // centred and frequency fanning outward (the #2902 law). The two-level sectioned arrangement of
    // §6a-group (#4800) was removed by owner ruling 2026-10-08 (#7184), so this is the only layout.
    public static IReadOnlyList<string> Arrange(IReadOnlyList<string> ids, IReadOnlyCollection<string> roles)
    {
        var rankOrder = RankOrderFor(roles);

        // A cell absent from the rank list keeps a stable position after the ranked ones, in input order.
        var order = new Dictionary<string, int>(ids.Count);
        for (var i = 0; i < ids.Count; i++)
            order.TryAdd(ids[i], i);

        int Rank(string id)
        {
            var i = Array.IndexOf(rankOrder, id);
            return i < 0 ? rankOrder.Length + order[id] : i;
        }

        return FanOutFromCentre([.. ids.OrderBy(Rank)]);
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
        ActualId, PaymentsId, ClientsId, StudioId,
        OrdersId, MembershipsId,
        // «Товари» left this list (#6956); «Сторінки»/«Шляхи» left it too (#6954) — now settings catalogues.
        // #5246 ranked «Навчання» here; #6136 reverses #5246 and Resolve no longer emits EnrollmentsId (or
        // DiscoverId, below) for a Host facet at all, so both ids are removed from this rank list rather
        // than left as dead entries — see FeedGroupPolicy.Resolve's #6136 comment for the rationale.
        PractitionersId, FavoritesId,
        // #4646 — at the back edge: a lease is proposed occasionally, one of the lowest-frequency cells.
        // «pro-upgrade» used to close the list past this one (#3183); #6490 retired it as a ring cell
        // entirely (moved to FlowAccountMenu), so this is the tail again. FeedGroupOrderTests pins the
        // resulting sequence.
        HostLeasesId,
    ];

    // Teacher lives in their own teaching first (Розклад, now carrying «Простори» as its «Вільні» sub-view,
    // #6295), then the shared studio operational cells, then the consumer relationship feeds. No
    // Студія/Повідомлення/Практики, and since #6299 no Клієнти/Замовлення/Товари/Абонементи (host-only).
    // NewStudentsId held rank 2 («Учні», right after «Розклад») until #4908 stopped resolving that cell
    // for a teacher at all (it never had a writer then); #4953 restores it to that exact rank now that
    // both writers to relationships.teacher_student_edges are reachable — see FeedGroupOrderTests.
    private static readonly string[] TeacherRankOrder =
    [
        ActualId, ScheduleId, NewStudentsId, PaymentsId,
        // #6299 removed «Клієнти», «Замовлення», «Товари» and «Абонементи» (Host only now); every cell
        // behind them moves up, and no new cell takes a vacated rank.
        BookingsId,
        // «Сторінки»/«Шляхи» left this rank list with their feed cells (#6954 — now settings catalogues).
        // #5246 ranked «Навчання» here too; #6136 removes EnrollmentsId/DiscoverId from this list for the
        // same reason as HostRankOrder above — see FeedGroupPolicy.Resolve's #6136 comment.
        FavoritesId,
        // #5655/#5953, merged by #6296 into one «Студії» entry — APPENDED, not inserted, exactly as
        // «pro-upgrade» is on the host list: an append leaves every existing cell at its current position
        // relative to «Актуальне», and what is in flight between me and the studios is the
        // lowest-frequency thing a practitioner reads (checked when they wonder, not daily). Being
        // worst-ranked also leaves «Учні» at rank 2 untouched, so the ring is what FeedGroupOrderTests pins.
        StudioRelationsId,
        // #6948 — appended for the same reason: last, so every existing cell keeps its position relative to
        // «Актуальне». It is a mirror, not a job, and the least often opened.
        TrustId,
    ];

    // Student was three cells (ring == dock, #2903): Актуальне centred, Обране and Досліджуй one swipe each
    // side. #5246 adds «Навчання» right after «Актуальне» — the student's own unfinished curriculum work
    // is closer in kind and frequency to their own commitments than to the relationship lenses (Обране/
    // Досліджуй) that follow it.
    private static readonly string[] StudentRankOrder = [ActualId, EnrollmentsId, FavoritesId];

    // GridRowsFor(ids, roles) — the workspace grid's rows, top-down (#6264, owner sketch 2026-09-25:
    // «без груп и линий»). The grid is not the ring: it has no centre, no swipe and no sections, so it
    // does not take Arrange's fan-out. Each facet reads work first and the consumer
    // lenses LAST, because the grid is bottom-anchored and the last row is the one under the thumb.
    //
    // #6490 — the business cells are ONE flat, packed flow, not one row per owner-sketch cluster, and
    // not a fixed row-count split either (#6518 reverts PR #6514's PackBalanced/BusinessRows: dividing a
    // facet's tiles evenly across a fixed row target stopped filling each row to the grid's actual column
    // capacity — Teacher's 6 tiles split 3+3 instead of the desired 4+2 — which is the opposite of what
    // "заповненість сітки" asked for). The two owner-sketch clusters are concatenated (GridOrderFor)
    // rather than rendered as separate rows: grouping survives as an ORDERING key, not a rendering
    // boundary. `.ws-row`'s own `flex-wrap` (unchanged CSS) then does real column-capacity packing on
    // that one list at whatever tier applies (4/6/8 columns, docs/ui/pages/workspace/spec.md → Layout) —
    // no server-side viewport knowledge needed, and the row count this produces (1/2/3 at current tile
    // counts for Student/Teacher/Host) is a byproduct of tile count, not a target this code picks. An id
    // the facet's order does not name is appended to the END of the business flow, never dropped — where
    // a cell still waiting for its fold (#6267/#6270/#6274) stays reachable until the fold removes it.
    // The one exception is an id the facet OMITS on purpose (GridOmitsFor): it stays a ring cell, not a
    // tile. The consumer lenses (`Last`) are never resequenced, but since #6944 they TRAIL the business
    // flow in the same single row instead of forming a fixed last row: that row only existed to keep
    // «Актуальне» bottom-left, and the tile is a dock key now. «Pro» stays retired as a ring/grid cell
    // (PR #6514) — that half of the correction was unrelated to row math and is not reverted here; it
    // lives in FlowAccountMenu.
    public static IReadOnlyList<IReadOnlyList<string>> GridRowsFor(
        IReadOnlyList<string> ids, IReadOnlyCollection<string> roles)
    {
        var order = GridOrderFor(roles);
        var omitted = GridOmitsFor(roles);
        var present = ids.Where(id => !omitted.Contains(id)).ToHashSet();

        var business = order.Business.Where(present.Contains).ToList();
        var last = order.Last.Where(present.Contains).ToList();

        var named = order.Business.Concat(order.Last).ToHashSet();
        business.AddRange(ids.Where(id => !named.Contains(id) && !omitted.Contains(id)).Distinct());

        // #6944 — ONE flat flow, the consumer lenses trailing the business cells. The separate fixed last row
        // existed to keep «Актуальне» bottom-left under the thumb; that tile is a dock key now, so there is
        // nothing left for a row boundary to protect, and keeping one only left short lines (Host on a phone
        // was 4+4+2+2). `.ws-row`'s flex-wrap packs the single list to the tier's column count.
        List<string> flow = [.. business, .. last];
        return flow.Count > 0 ? [flow] : [];
    }

    // One facet's grid order: `Business` is every owner-sketch cluster concatenated (member order within
    // a cluster, and cluster order, both untouched — only the rendered ROW BOUNDARY between clusters is
    // gone, #6490); `Last` is the consumer-lens run that trails it in the same single row (#6944).
    private readonly record struct GridOrder(string[] Business, string[] Last);

    // #6616 — «Навч. плани» closes the LAST row for Host and Teacher (owner: «перенеси учебные планы ...
    // вниз, за "страницы"»). On the 8-column tier Host's business flow was 9 tiles — an eight-tile line
    // plus «Навч. плани» alone on a second one, three lines in all; out of the flow it fits one line, so
    // the launcher is two rows. Without the tile the appended-unnamed rule would put it back at the end
    // of the business flow, so it is named in Last.
    //
    // Host is the owner's sketch verbatim, clusters concatenated: "the studio's day" then "money and
    // goods". «Черга» is gone from the grid entirely — #6268 folds it into «Бронювання» as a sub-view, not
    // a sibling tile (the same treatment #6269 gave «Заняття»); «Повідомлення» (#6266) is not in the
    // sketch and the epic keeps it, so it closes the money cluster. «Pro» (#3183) used to close it too —
    // retired as a ring/grid cell by #6490, moved to FlowAccountMenu.
    private static readonly GridOrder HostGridOrder = new(
        Business:
        [
            StudioId, PractitionersId, ClientsId,
            PaymentsId, MembershipsId, HostLeasesId, OrdersId,
        ],
        // «Сторінки»/«Шляхи» left the grid with their feed cells (#6954 — now settings catalogues).
        Last: []);

    // By the same rule as Host. #6299 took the studio-business cells out (the #6273 ruling); #6295 folded
    // «Простори» into «Розклад» as its «Вільні» sub-view, and #6296 merged «Запити»/«Оренда приміщень» into
    // one «Студії» tile, so neither is a tile of its own here anymore. #6298 finalised this set: the
    // Teacher Features it waited on have landed. «Досягнення» (Pro-only) stays unnamed, so it is appended
    // to the business flow, until #6274 replaces it.
    //
    // The owner asked for TWO rows on a phone once «Обране» left the grid: with five business tiles and
    // three lenses that is 4+1 then 3, three lines. «Оплати» therefore closes the last row, after the
    // lenses, so the eight tiles were two full lines of four with «Актуальне» bottom-left. #6944 took
    // «Актуальне» out of the grid (a dock key now) and merged both runs into one flow: seven tiles.
    private static readonly GridOrder TeacherGridOrder = new(
        Business: [ScheduleId, BookingsId, NewStudentsId, StudioRelationsId],
        // «Сторінки»/«Шляхи» left the grid with their feed cells (#6954 — now settings catalogues).
        Last: [PaymentsId]);

    // #6351 — one sequence in the owner's order. #6368 took «Обране» out of it (below), and #6944 took
    // «Актуальне» out too (a dock key), so the tiles are one line at every width (#7202 then took the public-directory «Викладачі» tile out). No business cluster: Student was
    // already the one-flat-row shape #6490 generalises to Host/Teacher.
    private static readonly GridOrder StudentGridOrder = new(
        Business: [],
        Last: [EnrollmentsId]);

    // Cells a facet's launcher grid leaves out on purpose — they stay ring cells, one swipe from
    // «Актуальне», and GridRowsFor does not append them back as unnamed. #6368 (owner, 2026-09-27): a
    // Student's «Обране» сат alone on a second line on a phone («одинокая кнопка "избранное" никуда не
    // годится, можно ее просто убрать, у студента не так много фидов»).
    // Teacher and Host follow (owner, 2026-09-30: «убираем избранное» from the mobile launcher).
    //
    // #6944 (epic #6941, owner 2026-10-04): «Актуальне» leaves the grid too — it is a dock key now (FlowDock
    // spec), so the sheet no longer carries it as a tile. It stays the ring's centre cell; only the tile is gone.
    //
    // #6948: «Довіра» stays a ring cell only. The owner shaped the Teacher grid (two lines, seven tiles), and a
    // private mirror the practitioner opens rarely is not worth an eighth tile; it is one swipe from «Актуальне»
    // and reachable by the old `/practitioner/trust` link.
    private static readonly HashSet<string> GridOmits = [FavoritesId, ActualId, TrustId];

    private static IReadOnlySet<string> GridOmitsFor(IReadOnlyCollection<string> roles) => GridOmits;

    private static GridOrder GridOrderFor(IReadOnlyCollection<string> roles) =>
        roles.Contains(FlowOSRoles.Host) ? HostGridOrder
        : roles.Contains(FlowOSRoles.Teacher) ? TeacherGridOrder
        : StudentGridOrder;

    private static string[] RankOrderFor(IReadOnlyCollection<string> roles) =>
        roles.Contains(FlowOSRoles.Host) ? HostRankOrder
        : roles.Contains(FlowOSRoles.Teacher) ? TeacherRankOrder
        : StudentRankOrder;

    // The fan: index 0 is the centre anchor, the rest alternate outward — odd index to the right side,
    // even to the left (reversed so the left arm reads centre-outward too).
    private static List<string> FanOutFromCentre(List<string> ranked)
    {
        if (ranked.Count <= 1)
            return ranked;

        var left = new List<string>();
        var right = new List<string>();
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
