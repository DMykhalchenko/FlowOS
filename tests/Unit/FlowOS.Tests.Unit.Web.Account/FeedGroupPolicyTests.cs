using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Feed;
using FlowOS.Web.Settings;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

// #2902 — Resolve returns the ring CENTRE-ANCHORED: the lowest-rank present cell (the facet anchor,
// «Актуальне» when Student is in the set) sits at the centre, and the rest fan out alternating sides
// outward by operational-frequency rank. The per-role WHICH-cells-resolve contract (counts, AllowsCreate,
// host-only membership) is unchanged by every pass since; only their ORDER moves. These single-role calls
// exercise the pure function's facet blocks directly — production always includes Student (see the
// [Student, …] centre = «Актуальне» invariant covered by FeedGroupOrderTests).
//
// #4800 — every facet here is past the ~7-cell threshold, so the ring is TWO levels (§6a-group) and the
// anchor law governs the TOP one. Resolve's flat list is the section arrangement: units in ring order,
// each section's cells contiguous behind it in plain rank order. The consequence for this file is that
// «what is centred» is a question about the top-ring projection (TopRingCentre below), never about an
// index into the flat list — those two were the same sentence before this issue and are not now. #4835
// migrated the three order assertions here that still spoke the old law and left main red.
public sealed class FeedGroupPolicyTests
{
    [Fact]
    public void Resolve_StudentOnly_YieldsActualCentred()
    {
        var groups = FeedGroupPolicy.Resolve([FlowOSRoles.Student]);

        // Four cells (ring == dock, #2903 + #5246): «Актуальне» centred, «Навчання» one swipe right,
        // «Обране» one swipe left, «Досліджуй» two swipes right.
        Assert.Equal(
            [FeedGroupPolicy.FavoritesId, FeedGroupPolicy.ActualId, FeedGroupPolicy.EnrollmentsId, FeedGroupPolicy.DiscoverId],
            groups.Select(g => g.Id).ToArray());
        Assert.False(groups.Single(g => g.Id == FeedGroupPolicy.FavoritesId).AllowsCreate);
    }

    // #6368 — the Student's launcher grid leaves «Обране» out on purpose (owner: a lone tile on a phone's
    // second line), while the ring keeps it. It must not come back through the "append an unnamed cell"
    // rule, and Teacher/Host keep it in their consumer row.
    [Fact]
    public void GridRowsFor_Student_OmitsFavorites_WhileTheRingKeepsIt()
    {
        string[] roles = [FlowOSRoles.Student];
        var ringIds = FeedGroupPolicy.Resolve(roles).Select(g => g.Id).ToList();
        ringIds.Add(FeedGroupPolicy.PublicPractitionersTileId);

        var rows = FeedGroupPolicy.GridRowsFor(ringIds, roles);

        Assert.Contains(FeedGroupPolicy.FavoritesId, ringIds);
        Assert.Equal(
            [FeedGroupPolicy.DiscoverId, FeedGroupPolicy.PublicPractitionersTileId, FeedGroupPolicy.EnrollmentsId],
            Assert.Single(rows));
    }

    // #6944 — «Актуальне» is a dock key, so no facet's launcher grid carries it as a tile, while the ring
    // keeps it as the centre cell and the grid does not append it back through the unnamed-cell rule.
    [Theory]
    [InlineData(FlowOSRoles.Student)]
    [InlineData(FlowOSRoles.Teacher)]
    [InlineData(FlowOSRoles.Host)]
    public void GridRowsFor_EveryFacet_OmitsActual_WhileTheRingKeepsIt(string role)
    {
        string[] roles = role == FlowOSRoles.Student ? [FlowOSRoles.Student] : [FlowOSRoles.Student, role];
        var ids = FeedGroupPolicy.Resolve(roles).Select(g => g.Id).ToList();

        var rows = FeedGroupPolicy.GridRowsFor(ids, roles);

        Assert.Contains(FeedGroupPolicy.ActualId, ids);
        Assert.DoesNotContain(FeedGroupPolicy.ActualId, rows.SelectMany(r => r));
    }

    [Theory]
    [InlineData(FlowOSRoles.Teacher)]
    [InlineData(FlowOSRoles.Host)]
    public void GridRowsFor_TeacherAndHost_OmitFavorites_WhileTheRingKeepsIt(string role)
    {
        string[] roles = [FlowOSRoles.Student, role];
        var ids = FeedGroupPolicy.Resolve(roles).Select(g => g.Id).ToList();

        var rows = FeedGroupPolicy.GridRowsFor(ids, roles);

        Assert.Contains(FeedGroupPolicy.FavoritesId, ids);
        Assert.DoesNotContain(FeedGroupPolicy.FavoritesId, rows.SelectMany(r => r));
    }

    // #6490 / #6518 — owner report: a template row hard-capped at 3-4 ids rendered as its own line
    // regardless of how many columns the current tier actually offered, wasting width whenever a cluster
    // was shorter than the tier's column count. PR #6514 tried a FIXED 3-row balanced split instead, but
    // that stopped filling each row to the grid's actual column capacity (a 6-tile Teacher set became
    // 3+3, not 4+2) — #6518 reverts to this: the business portion is ONE flat, packed flow instead of one
    // row per owner-sketch cluster or a fixed row count, so #6472's old ascending-length resequencing
    // (below) no longer applies — there is only one business row to place ids into, and `.ws-row`'s own
    // CSS `flex-wrap` does the actual column-capacity packing client-side.
    [Fact]
    public void GridRowsFor_Teacher_PacksAllBusinessClusters_IntoOneFlatRow_RankOrderPreserved()
    {
        string[] roles = [FlowOSRoles.Teacher];
        string[] ids =
        [
            FeedGroupPolicy.ScheduleId, FeedGroupPolicy.BookingsId, FeedGroupPolicy.LearningPathsId,
            FeedGroupPolicy.PaymentsId,
            FeedGroupPolicy.ActualId, FeedGroupPolicy.FavoritesId, FeedGroupPolicy.ContentId,
        ];

        var rows = FeedGroupPolicy.GridRowsFor(ids, roles);

        // #6944 — one flat flow: the business cells, then the consumer lenses trailing them in the same row.
        // «Оплати» (the second cluster's own member) trails «Розклад»/«Бронювання» (the first cluster), it
        // does not float above them the way #6472's old resequencing would have placed a shorter cluster;
        // #6616 — «Навч. плани» closes the lenses, after «Сторінки».
        Assert.Equal(
            [FeedGroupPolicy.ScheduleId, FeedGroupPolicy.BookingsId, FeedGroupPolicy.ContentId,
             FeedGroupPolicy.LearningPathsId, FeedGroupPolicy.PaymentsId],
            Assert.Single(rows));
    }

    // DoD (#6490/#6518): an account missing some named business ids (feature-gated, or nothing to show
    // yet) packs into a SHORTER business row than a fully-populated account — never a separate extra row,
    // and never the same length regardless of how much is actually present.
    // #6616 — at the 8-column tier the owner's Host screenshot had nine business tiles (an eight-tile line
    // plus «Навч. плани» alone) and three lines in all. With the tile in the last row the business flow is
    // eight, so the launcher is two rows.
    [Fact]
    public void GridRowsFor_Host_LearningPathsClosesTheFlow_AfterTheBusinessCells()
    {
        string[] roles = [FlowOSRoles.Host];
        string[] ids =
        [
            FeedGroupPolicy.StudioId, FeedGroupPolicy.PractitionersId, FeedGroupPolicy.ClientsId, FeedGroupPolicy.BookingsId,
            FeedGroupPolicy.PaymentsId, FeedGroupPolicy.MembershipsId, FeedGroupPolicy.HostLeasesId,
            FeedGroupPolicy.NotificationsId, FeedGroupPolicy.LearningPathsId,
            FeedGroupPolicy.ActualId, FeedGroupPolicy.FavoritesId, FeedGroupPolicy.ContentId,
        ];

        var rows = FeedGroupPolicy.GridRowsFor(ids, roles);

        // #6944 — one flat row: eight business cells, then «Сторінки» and «Навч. плани» trailing them.
        var row = Assert.Single(rows);
        Assert.Equal(10, row.Count);
        Assert.DoesNotContain(FeedGroupPolicy.LearningPathsId, row.Take(8));
        Assert.Equal(
            [FeedGroupPolicy.ContentId, FeedGroupPolicy.LearningPathsId],
            row.Skip(8));
    }

    [Fact]
    public void GridRowsFor_Teacher_FewerPresentIds_PacksIntoAShorterRow_NotAnExtraRow()
    {
        string[] roles = [FlowOSRoles.Teacher];
        string[] full =
        [
            FeedGroupPolicy.ScheduleId, FeedGroupPolicy.BookingsId, FeedGroupPolicy.LearningPathsId,
            FeedGroupPolicy.NewStudentsId, FeedGroupPolicy.StudioRelationsId, FeedGroupPolicy.PaymentsId,
            FeedGroupPolicy.ActualId, FeedGroupPolicy.FavoritesId, FeedGroupPolicy.ContentId,
        ];
        // Two business ids feature-gated/absent for this account — everything else present.
        string[] partial = [.. full.Where(id => id != FeedGroupPolicy.NewStudentsId && id != FeedGroupPolicy.StudioRelationsId)];

        var fullRows = FeedGroupPolicy.GridRowsFor(full, roles);
        var partialRows = FeedGroupPolicy.GridRowsFor(partial, roles);

        Assert.Single(fullRows);
        Assert.Single(partialRows);
        Assert.True(partialRows[0].Count < fullRows[0].Count);
        // Rank order is respected across what remains — the two absent ids simply drop out, nothing else
        // in the flow moves or gets reordered.
        Assert.Equal(
            [FeedGroupPolicy.ScheduleId, FeedGroupPolicy.BookingsId, FeedGroupPolicy.ContentId,
             FeedGroupPolicy.LearningPathsId, FeedGroupPolicy.PaymentsId],
            partialRows[0]);
    }

    // #6298 — the Teacher grid measured for the two account shapes the audit (#6273) named. Resolve
    // depends on roles alone; the tenant only decides which resolved cells BIND, and for the Teacher facet
    // the one that needs a tenant is «Досягнення» (a Pro-tenant cell, DefaultActiveFeedStore) — so a
    // teacher with no tenant and a non-Pro studio owner wearing the Teacher hat see the same nine tiles.
    [Fact]
    public void GridRowsFor_Teacher_NoTenantAndNonProStudioOwner_SameSevenGridTilesInOneRow()
    {
        string[] roles = [FlowOSRoles.Student, FlowOSRoles.Teacher];
        string[] bound =
        [
            .. FeedGroupPolicy.Resolve(roles).Select(g => g.Id),
        ];

        var rows = FeedGroupPolicy.GridRowsFor(bound, roles);

        // #6948 +1 «Довіра» (Teacher only, ring-only — not a launcher tile), 9 → 10.
        Assert.Equal(10, bound.Length);
        Assert.Equal(
            [
                FeedGroupPolicy.ScheduleId, FeedGroupPolicy.BookingsId, FeedGroupPolicy.NewStudentsId,
                FeedGroupPolicy.StudioRelationsId, FeedGroupPolicy.ContentId, FeedGroupPolicy.LearningPathsId,
                FeedGroupPolicy.PaymentsId,
            ],
            Assert.Single(rows));
    }

    // The ring's answer for the same two shapes: Resolve arranges the DESCRIPTORS, so tenant-gated
    // binding cannot move the outcome — 9 or 10 cells are both past GroupingThreshold (7) and sectioned.
    [Fact]
    public void Resolve_Teacher_RingIsSectioned_WithOrWithoutTheProCell()
    {
        string[] roles = [FlowOSRoles.Student, FlowOSRoles.Teacher];
        var groups = FeedGroupPolicy.Resolve(roles);

        // #6948 +1 «Довіра», 9 → 10.
        Assert.Equal(10, groups.Count);
        Assert.True(groups.Count > FeedGroupPolicy.GroupingThreshold);
        Assert.Contains(groups, g => g.SectionId is not null);
    }

    [Fact]
    public void Resolve_Teacher_CentresSchedule_AndKeepsBlockContract()
    {
        var groups = FeedGroupPolicy.Resolve([FlowOSRoles.Teacher]);
        var ids = groups.Select(g => g.Id).ToArray();

        // 8 cells today (see the fold-history comment below the block-contract note for how the count
        // got here), no «Актуальне» (Student absent here). #4800 put the ring past the ~7-cell
        // threshold into TWO levels (§6a-group), so Resolve no longer returns the single-ring
        // centre-anchored fan-out of every cell — it returns the SECTION arrangement, flattened: each
        // top-level unit in ring order, and a section's own cells contiguous behind it in plain rank
        // order. The ids below are that arrangement, derived from TeacherRankOrder by hand rather than
        // copied off a failing run:
        //
        //   unit keys (a section ranks by its BEST cell) — Графік 1 (Розклад), Люди 2 (Учні), Фінанси 4
        //   (Оплати), Спільнота 13 (Зміст). #4953 restored «Учні» to TeacherRankOrder rank 2 (both
        //   writers to relationships.teacher_student_edges are reachable now — see FeedGroupPolicy.cs),
        //   which promotes «Люди»'s best-ranked cell back from «Клієнти» (rank 5, was rank 4 pre-#4953)
        //   to «Учні» itself — ahead of «Фінанси»'s rank 4, so Money and People swap back to their
        //   pre-#4908 sides. The teacher has no «Актуальне», so «Графік» — the section holding their
        //   lowest-rank cell — is unit 0, and the rest fan outward: Люди right, Фінанси left, Спільнота
        //   right. Left arm reads centre-outward, hence Фінанси first.
        //
        // What this test asserts did NOT change: the block contract below. Both the cell count and the
        // order moved, and only because #4953 gave the trio a real caller.
        // #5655 +1 «Запити» — appended at the TAIL of TeacherRankOrder, so it lands at the tail of
        // «Люди» (its section) and moves nothing: People's best rank is still «Учні» at 2.
        // #5953 +1 «Оренда приміщень» — appended at the tail of TeacherRankOrder too. Originally filed under
        // «Графік» (SectionClasses, where «Оренда» files: a hall is where classes happen); #6296 below
        // re-files it under «Люди» once it merges with «Запити».
        // #5243 +1 «Шляхи» — inserted directly after «Зміст» in TeacherRankOrder (its nearest neighbour by
        // subject), which is a WORSE rank than «Заняття»'s other cells but still better than the appended
        // «Оренда приміщень», so within «Графік» it lands here, last before «Оренда приміщень».
        // #6269 −1 «Заняття» (folded into «Розклад» as «Чернетки»/«Усі», §6a-subview), 16 → 15.
        // #6268 −1 «Черга» (folded into «Бронювання» as a sub-view, §6a-subview), 15 → 14.
        // #6299 −4 «Клієнти»/«Замовлення»/«Товари»/«Абонементи» (Host only now: studio business, not a
        // teacher's job — the #6273 ruling), 14 → 10.
        // #6295 −1 «Простори» (folded into «Розклад» as «Вільні», §6a-subview — #6273 Q3), 10 → 9. Every
        // section keeps its best cell, so the units and their sides do not move: «Фінанси» is «Оплати»
        // alone, «Люди» keeps «Учні» at rank 2, and «Графік»'s best cell is still «Розклад» at rank 1.
        // #6296 −1 «Студії» merges «Запити» and «Оренда приміщень» into one entry (owner ruling on #6273 Q4,
        // 2026-09-26), 9 → 8. It takes the tail rank «Запити» held in TeacherRankOrder, so «Люди» is
        // unaffected (still best-ranked by «Учні» at 2); «Графік» loses «Оренда приміщень» entirely, since
        // the merged cell now files under «Люди» rather than «Графік» (component-canon §6a-subview note
        // on this fold — both sub-views ask "who might I work with").
        // #6945 −1 «Досягнення» (hidden until #6274), 8 → 7: that is no longer past GroupingThreshold, so
        // the Teacher ring is the flat fan (no sections) about «Розклад» — «Розклад» still sits dead centre.
        // #6948 +1 «Довіра», 7 → 8: past GroupingThreshold again, so the Teacher ring is two-level (§6a-group,
        // owner ruling on #7028) and «Довіра» files under «Люди» beside «Студії» and «Учні».
        Assert.Equal(8, groups.Count);
        Assert.Equal(
            [
                FeedGroupPolicy.PaymentsId, FeedGroupPolicy.ScheduleId, FeedGroupPolicy.BookingsId, FeedGroupPolicy.LearningPathsId,
                FeedGroupPolicy.NewStudentsId, FeedGroupPolicy.StudioRelationsId, FeedGroupPolicy.TrustId,
                FeedGroupPolicy.ContentId,
            ],
            ids);
        Assert.Equal(FeedGroupPolicy.SectionPeople, groups.Single(g => g.Id == FeedGroupPolicy.TrustId).SectionId);
        // Two-level now: the top-ring centre is the «Графік» section holding «Розклад», not a cell.
        Assert.Equal(FeedGroupPolicy.SectionClasses, TopRingCentre(groups));

        // Create affordances: «Розклад» allows create (the CreateMenu's event types).
        Assert.True(groups.Single(g => g.Id == FeedGroupPolicy.ScheduleId).AllowsCreate);
        Assert.False(groups.Single(g => g.Id == FeedGroupPolicy.ContentId).AllowsCreate);

        // «Повідомлення»/«Практики» stay HOST-only — a teacher never sees them (#2514/#2543).
        Assert.DoesNotContain(groups, g => g.Id == FeedGroupPolicy.NotificationsId);
        Assert.DoesNotContain(groups, g => g.Id == FeedGroupPolicy.PractitionersId);
        Assert.DoesNotContain(groups, g => g.Id == FeedGroupPolicy.StudioId);
        // «Оренда» is host-only for the same reason (#4646): leasing out the venue's space is the
        // studio's act, and a Teacher facet on the same tenant must not acquire it silently.
        Assert.DoesNotContain(groups, g => g.Id == FeedGroupPolicy.HostLeasesId);
        // «Учні» is back (#4953): both writers to relationships.teacher_student_edges are reachable now
        // (the booking path since #5160/DEC-119, the manual named-exception path since this issue).
        Assert.Contains(groups, g => g.Id == FeedGroupPolicy.NewStudentsId);
        // «Студії» (#6296) merges «Запити» (#5655, the requests THEY sent — only they may withdraw,
        // RequireInitiator, DEC-129) and «Оренда приміщень» (#5953). AllowsCreate is false: neither
        // sub-view has a create trigger — sending a request needs the find-space SEARCH surface, and
        // proposing a lease is the landlord's act.
        Assert.Contains(groups, g => g.Id == FeedGroupPolicy.StudioRelationsId);
        var studioRelations = groups.Single(g => g.Id == FeedGroupPolicy.StudioRelationsId);
        Assert.False(studioRelations.AllowsCreate);
        Assert.NotNull(studioRelations.SubViews);
        Assert.Equal(
            [(FeedGroupPolicy.ViewLeases, FeedRole.LeasedHalls), (FeedGroupPolicy.ViewSent, FeedRole.CollaborationRequests)],
            studioRelations.SubViews!.Select(v => (v.ViewId, v.Role)));
        Assert.All(studioRelations.SubViews!, v => Assert.Equal(FeedGroupPolicy.StudioRelationsId, v.Id));
        Assert.All(studioRelations.SubViews!, v => Assert.False(v.AllowsCreate));
    }

    [Fact]
    public void Resolve_Host_CentresPayments_AndKeepsBlockContract()
    {
        var groups = FeedGroupPolicy.Resolve([FlowOSRoles.Host]);
        var ids = groups.Select(g => g.Id).ToArray();

        // 16 cells, no «Актуальне» here either, so the same two-level arrangement applies (§6a-group,
        // #4800) and the same derivation gives the order below:
        //
        //   unit keys — Фінанси 1 (Оплати), Люди 2 (Клієнти), Графік 3 (Заняття), Спільнота 11 (Зміст).
        //   A host lives in «Оплати», so «Фінанси» is unit 0 — which is exactly the #2902 promise that
        //   §6a-group carries up to the top level — and the rest fan out: Люди right, Графік left,
        //   Спільнота right.
        //
        // «Оренда» (#4646) keeps its rank and therefore sits at the tail of «Графік», rather than at
        // the ring's wrap seam as it did when the ring had one level. That is the level change, not a
        // re-ranking: the cell never moved in the rank list. «pro-upgrade» (#3183) used to sit at the
        // tail of «Фінанси» for the same reason — #6490 retired it as a ring cell entirely (moved to
        // FlowAccountMenu), so it no longer resolves at all.
        // «Запити» (#5655) is TEACHER-only, the mirror of «Оренда»'s host-only rule: a request sent TO a
        // studio is answered on its instructor roster (DEC-129), not in its feed — so the host count is
        // unchanged by that issue. #6296 merges it with «Оренда приміщень» into «Студії», still TEACHER only.
        Assert.DoesNotContain(FeedGroupPolicy.CollaborationRequestsId, ids);
        Assert.DoesNotContain(FeedGroupPolicy.StudioRelationsId, ids);
        Assert.DoesNotContain(FeedGroupPolicy.ProUpgradeId, ids);
        // #5243 +1 «Шляхи» — inserted directly after «Сторінки» in HostRankOrder (its nearest neighbour
        // by subject), one place before «Оренда» (FeedGroupOrderTests pins the same insertion).
        // #6269 −1 «Заняття» (folded into «Розклад» as «Чернетки»/«Усі», §6a-subview), 16 → 15.
        // #6268 −1 «Черга» (folded into «Бронювання» as a sub-view, §6a-subview), 15 → 14.
        // #6490 −1 «pro-upgrade» (retired as a ring cell, moved to FlowAccountMenu), 14 → 13.
        // #6945 −1 «Досягнення» (hidden until #6274), 13 → 12.
        // #6956 −1 «Товари» (retired as a feed cell — shop catalogue moved to the `shop` settings category), 12 → 11.
        Assert.Equal(11, groups.Count);
        Assert.Equal(
            [
                FeedGroupPolicy.StudioId, FeedGroupPolicy.BookingsId,
                FeedGroupPolicy.LearningPathsId, FeedGroupPolicy.HostLeasesId,
                FeedGroupPolicy.PaymentsId, FeedGroupPolicy.OrdersId,
                FeedGroupPolicy.MembershipsId,
                FeedGroupPolicy.ClientsId, FeedGroupPolicy.NotificationsId,
                FeedGroupPolicy.PractitionersId,
                FeedGroupPolicy.ContentId,
            ],
            ids);

        Assert.Equal(FeedGroupPolicy.SectionMoney, TopRingCentre(groups));

        // «Студія» allows create (event types); «Клієнти» does NOT (#3223 — the «Додати подію» menu creates
        // a class, not a client; see the teacher test).
        Assert.True(groups.Single(g => g.Id == FeedGroupPolicy.StudioId).AllowsCreate);
        Assert.False(groups.Single(g => g.Id == FeedGroupPolicy.ClientsId).AllowsCreate);

        // #6596 — «Клієнти» splits into «Активні | Усі»; the FIRST sub-view is the default, so «Активні» leads.
        var clients = groups.Single(g => g.Id == FeedGroupPolicy.ClientsId);
        Assert.NotNull(clients.SubViews);
        Assert.Equal(
            [(FeedGroupPolicy.ViewActive, FeedRole.Clients), (FeedGroupPolicy.ViewAll, FeedRole.Clients)],
            clients.SubViews!.Select(v => (v.ViewId, v.Role)));
        Assert.False(groups.Single(g => g.Id == FeedGroupPolicy.PaymentsId).AllowsCreate);
        Assert.False(groups.Single(g => g.Id == FeedGroupPolicy.NotificationsId).AllowsCreate);
        // #6267 — «Види абонементів» is no longer a cell: it is the «Види» sub-view of «Абонементи»
        // (§6a-subview). Neither sub-view carries the CreateMenu trigger (#3731): each one's own affordance
        // routes to its FORM, not to the event-creation sheet.
        Assert.DoesNotContain(groups, g => g.Id == FeedGroupPolicy.MembershipPlansId);
        var memberships = groups.Single(g => g.Id == FeedGroupPolicy.MembershipsId);
        Assert.Equal(
            [(FeedGroupPolicy.ViewIssued, FeedRole.Memberships), (FeedGroupPolicy.ViewPlans, FeedRole.MembershipPlans)],
            memberships.SubViews!.Select(v => (v.ViewId, v.Role)));
        Assert.All(memberships.SubViews!, v => Assert.Equal(FeedGroupPolicy.MembershipsId, v.Id));
        Assert.All(memberships.SubViews!, v => Assert.False(v.AllowsCreate));
        // «Оренда» likewise (#4646): its create trigger routes to the propose FORM — a proposal takes
        // four arguments, which the event-creation sheet cannot express.
        Assert.False(groups.Single(g => g.Id == FeedGroupPolicy.HostLeasesId).AllowsCreate);

        // «Повідомлення»/«Практики» are HOST-only — present here, absent for the teacher (#2514/#2543).
        Assert.Contains(groups, g => g.Id == FeedGroupPolicy.NotificationsId);
        Assert.Contains(groups, g => g.Id == FeedGroupPolicy.PractitionersId);
        Assert.Contains(groups, g => g.Id == FeedGroupPolicy.HostLeasesId);
    }

    [Fact]
    public void Resolve_TeacherAndHost_YieldsPaymentsOnce()
    {
        // FeedGroupPolicy.Resolve is a pure function callable with any role combination — FeedPage's own
        // ResolveRoles never actually mixes Teacher+Host in one call (roles never mix, #2061/#2072), but
        // this guards the resolver itself: Payments must not be duplicated when both facet roles are
        // present at once (#2326 — a per-facet-block Add would have yielded two "payments" descriptors).
        var groups = FeedGroupPolicy.Resolve([FlowOSRoles.Teacher, FlowOSRoles.Host]);

        Assert.Single(groups, g => g.Id == FeedGroupPolicy.PaymentsId);
        // «Досягнення» is hidden until #6274 (#6945) — no facet resolves it.
        Assert.DoesNotContain(groups, g => g.Id == FeedGroupPolicy.AchievementsId);
        Assert.Single(groups, g => g.Id == FeedGroupPolicy.ContentId);
        // #6956 — «Товари» is no longer a feed cell: the shop catalogue moved to the `shop` settings category.
        Assert.DoesNotContain(groups, g => g.Id == FeedGroupPolicy.ProductsId);
        Assert.Single(groups, g => g.Id == FeedGroupPolicy.OrdersId);
        Assert.Single(groups, g => g.Id == FeedGroupPolicy.MembershipsId);
        // #6269 — «Заняття» is no longer a cell: its statuses are sub-views of «Розклад» on both facets.
        Assert.DoesNotContain(groups, g => g.Id == FeedGroupPolicy.SlotsId);
        // #6268 — «Черга» is no longer a cell either: it is the «Черга» sub-view of «Бронювання», resolved
        // once through the same single OR conditional as «Оплати»/«Досягнення» above.
        Assert.DoesNotContain(groups, g => g.Id == FeedGroupPolicy.WaitlistId);
        Assert.Single(groups, g => g.Id == FeedGroupPolicy.BookingsId);
    }

    // #6299 — studio business, not a teacher's job (the #6273 ruling). These leave the Teacher facet and
    // stay exactly as they were on Host, so no cell becomes unreachable for the account that had it.
    // (#6956 retired the fourth, «Товари», as a feed cell entirely — now the `shop` settings category.)
    [Theory]
    [InlineData(FeedGroupPolicy.ClientsId)]
    [InlineData(FeedGroupPolicy.MembershipsId)]
    [InlineData(FeedGroupPolicy.OrdersId)]
    public void Resolve_StudioBusinessCell_IsHostOnly(string id)
    {
        Assert.DoesNotContain(FeedGroupPolicy.Resolve([FlowOSRoles.Student, FlowOSRoles.Teacher]), g => g.Id == id);
        Assert.Single(FeedGroupPolicy.Resolve([FlowOSRoles.Student, FlowOSRoles.Host]), g => g.Id == id);
    }

    [Fact]
    public void Resolve_AllFacets_CentresActual_AndPreservesInventory()
    {
        // A degenerate combination (roles never mix in production); it guards that the fan-out drops no
        // cell and still centres «Актуальне» when it is present. HostRankOrder wins (Host present), and
        // the teacher-only cells absent from it are appended, not dropped.
        var groups = FeedGroupPolicy.Resolve([FlowOSRoles.Student, FlowOSRoles.Teacher, FlowOSRoles.Host]);
        var ids = groups.Select(g => g.Id).ToList();

        // #3183 +1 «pro-upgrade» (Host descriptor); #3731 +1 «Види абонементів»; #4646 +1 «Оренда» (Host-only);
        // #4908 dropped «Учні» (no writer then) to 21; #4953 restores it (both writers reachable now —
        // FeedGroupPolicy.cs), back to 22, the pre-#4908 count.
        // #5655 +1 «Запити» (Teacher descriptor), 22 → 23.
        // #5953 +1 «Оренда приміщень» (Teacher descriptor — the grantee's end of «Оренда», which stays
        // Host-only), 23 → 24. Both ends of one aggregate resolve here only because this test asks for
        // every facet at once; no real actor wears Teacher and Host together.
        // #5243 +1 «Шляхи» (both Teacher and Host descriptor, one data source — resolved once, same as
        // «Оплати» in Resolve_TeacherAndHost_YieldsPaymentsOnce above), 24 → 25.
        // #5246 had added «Навчання» here too (Student descriptor, always resolved alongside
        // Actual/Favorites/Discover), 25 → 26 — but #6136 gates «Навчання»/«Досліджуй» on the PURE
        // Student facet only, and this combination also carries Teacher+Host, so neither is added:
        // back down to 24.
        // #6267 folds «Види абонементів» into «Абонементи» as a sub-view (§6a-subview), 24 → 23.
        // #6269 folds «Заняття» into both «Розклад» cells as sub-views, 23 → 22.
        // #6268 folds «Черга» into «Бронювання» as a sub-view, 22 → 21.
        // #6295 folds «Простори» (Teacher descriptor) into «Розклад» as a sub-view, 21 → 20.
        // #6296 merges «Запити» and «Оренда приміщень» (both Teacher descriptors, added separately at 23/24
        // above) into one «Студії» descriptor, 20 → 19.
        // #6490 retires «pro-upgrade» as a ring cell entirely (moved to FlowAccountMenu), 19 → 18.
        // #6945 hides «Досягнення» until #6274, 18 → 17.
        // #6948 +1 «Довіра» (Teacher only), 17 → 18.
        // #6956 −1 «Товари» (retired as a feed cell — shop catalogue → the `shop` settings category), 18 → 17.
        Assert.Equal(17, ids.Count);
        Assert.Equal(17, ids.Distinct().Count());
        Assert.DoesNotContain(FeedGroupPolicy.EnrollmentsId, ids);
        Assert.DoesNotContain(FeedGroupPolicy.DiscoverId, ids);
        Assert.DoesNotContain(FeedGroupPolicy.ProUpgradeId, ids);

        // #4800 — the anchor law moved UP a level, so this is no longer a claim about the flat list.
        // A section's cells are contiguous and sections have different sizes, so the flat list's middle
        // index is not the anchor's position and asserting on it says nothing: here «Актуальне» sits at
        // index 9 of 22 purely because «Спільнота» and «Люди» happen to hold nine cells between them.
        // What §6a-group actually promises is that the TOP ring — one entry per section, plus every
        // section-less cell standing for itself — is centred on «Актуальне». That is what is asserted.
        Assert.Equal(FeedGroupPolicy.ActualId, TopRingCentre(groups));

        // And the level below still holds its own law: inside a section, plain rank order, no anchor.
        var money = ids.Where(id => groups.First(g => g.Id == id).SectionId == FeedGroupPolicy.SectionMoney);
        Assert.Equal(
            [
                FeedGroupPolicy.PaymentsId, FeedGroupPolicy.OrdersId,
                FeedGroupPolicy.MembershipsId,
            ],
            money);
    }

    // The top ring, as the adapter builds it: walk the arranged list and take each unit once — a
    // section by its id, a section-less cell by its own. Its centre is what the #2902 anchor law now
    // governs (§6a-group), which is why every «what is centred» assertion above goes through here
    // rather than indexing the flat list.
    private static string TopRingCentre(IReadOnlyList<FeedGroupDescriptor> groups)
    {
        var units = new List<string>();
        foreach (var g in groups)
        {
            var unit = g.SectionId ?? g.Id;
            if (!units.Contains(unit)) units.Add(unit);
        }
        return units[(units.Count - 1) / 2];
    }

    [Fact]
    public void Resolve_NoFacetRoles_YieldsEmpty()
    {
        Assert.Empty(FeedGroupPolicy.Resolve([]));
    }

    // #4325/#4329 — ProGatedIds' consistency with DefaultActiveFeedStore's isProSubject gate is asserted by
    // FeedGroupPolicyProGatedIdsGuardTests (tests/Architecture), which reads the store's source instead of
    // repeating the same literal set here. A copy of that literal in this file would be a tautology against
    // ProGatedIds itself, not a check against the store — exactly the gap #4329's review caught.

    // #6269 — «Заняття» folds into Host's «Розклад» as «Відкриті · Чернетки · Усі» (owner ruling
    // 2026-09-26): «Відкриті» keeps the parent's own role, the two status views are the retired cell's Slots.
    // (Teacher's «Розклад» used to carry the identical set — see Resolve_TeacherRozklad_CarriesSpacesInPlaceOfDrafts
    // below for why #6295 changed that.)
    [Fact]
    public void Resolve_HostRozklad_CarriesTheClassSubViews()
    {
        var cell = Assert.Single(FeedGroupPolicy.Resolve([FlowOSRoles.Student, FlowOSRoles.Host]), g => g.Id == FeedGroupPolicy.StudioId);

        Assert.NotNull(cell.SubViews);
        Assert.Equal([FeedGroupPolicy.ViewOpen, FeedGroupPolicy.ViewDrafts, FeedGroupPolicy.ViewAll], cell.SubViews!.Select(v => v.ViewId));
        Assert.Equal([FeedRole.Host, FeedRole.Slots, FeedRole.Slots], cell.SubViews!.Select(v => v.Role));
        Assert.All(cell.SubViews!, v => Assert.Equal(FeedGroupPolicy.StudioId, v.Id));
    }

    // #6295 (#6273 Q3) — Teacher's Rozklad (`schedule`) carries a DIFFERENT set: the "Available" sub-view
    // (the retired Spaces cell's own role, FeedRole.Spaces) takes the slot component-canon Section 6a-subview's
    // measured 390px budget had no room for as a true fourth segment, replacing the dedicated Drafts filter
    // rather than sitting beside it. A draft class stays visible inside the All sub-view via
    // SlotFeedItem.StudioName, so this is not the same three-segment set Host's Rozklad carries.
    [Fact]
    public void Resolve_TeacherRozklad_CarriesSpacesInPlaceOfDrafts()
    {
        var cell = Assert.Single(FeedGroupPolicy.Resolve([FlowOSRoles.Student, FlowOSRoles.Teacher]), g => g.Id == FeedGroupPolicy.ScheduleId);

        Assert.NotNull(cell.SubViews);
        Assert.Equal([FeedGroupPolicy.ViewOpen, FeedGroupPolicy.ViewSpaces, FeedGroupPolicy.ViewAll], cell.SubViews!.Select(v => v.ViewId));
        Assert.Equal([FeedRole.Teacher, FeedRole.Spaces, FeedRole.Slots], cell.SubViews!.Select(v => v.Role));
        Assert.All(cell.SubViews!, v => Assert.Equal(FeedGroupPolicy.ScheduleId, v.Id));
    }

    // #6295 — Spaces is no longer a sibling cell of Teacher's Rozklad; it only ever existed for Teacher
    // (never a Host cell), so it must not resolve as its own id any more.
    [Fact]
    public void Resolve_Teacher_NoLongerHasSpacesAsItsOwnCell()
    {
        var groups = FeedGroupPolicy.Resolve([FlowOSRoles.Student, FlowOSRoles.Teacher]);

        Assert.DoesNotContain(groups, g => g.Id == FeedGroupPolicy.SpacesId);
    }

    // #6268 — «Черга» folds into «Бронювання» as a sub-view (#6263 Principle B): one parent for both
    // facets, unlike «Заняття»'s two — a queued client is the same demand-for-a-class fact whoever is
    // reading it, so there is no Host/Teacher split to carry.
    [Theory]
    [InlineData(FlowOSRoles.Host)]
    [InlineData(FlowOSRoles.Teacher)]
    public void Resolve_Bookings_CarriesTheQueueSubView(string role)
    {
        var cell = Assert.Single(FeedGroupPolicy.Resolve([FlowOSRoles.Student, role]), g => g.Id == FeedGroupPolicy.BookingsId);

        Assert.NotNull(cell.SubViews);
        Assert.Equal(FeedGroupPolicy.ViewAll, cell.SubViews![0].ViewId);
        Assert.Equal(FeedGroupPolicy.ViewQueue, cell.SubViews![1].ViewId);
        Assert.Equal(FeedRole.Bookings, cell.SubViews![0].Role);
        Assert.Equal(FeedRole.Waitlist, cell.SubViews![1].Role);
        Assert.All(cell.SubViews!, v => Assert.Equal(FeedGroupPolicy.BookingsId, v.Id));
        Assert.All(cell.SubViews!, v => Assert.False(v.AllowsCreate));
    }

    // #6236 (owner ruling 2026-09-30) — «Інтерес» is the THIRD sub-view of «Бронювання», and TEACHER only: a
    // student asks a person, so a studio owner is answered through their own Teacher hat and Host keeps two
    // segments. The Host case is the control — it proves the third segment is gated, not merely present.
    [Fact]
    public void Resolve_Bookings_TeacherGetsTheInterestSubView_AsTheThirdSegment()
    {
        var cell = Assert.Single(FeedGroupPolicy.Resolve([FlowOSRoles.Student, FlowOSRoles.Teacher]), g => g.Id == FeedGroupPolicy.BookingsId);

        Assert.Equal(
            [FeedGroupPolicy.ViewAll, FeedGroupPolicy.ViewQueue, FeedGroupPolicy.ViewInterest],
            cell.SubViews!.Select(v => v.ViewId));
        var interest = cell.SubViews![2];
        Assert.Equal(FeedRole.SessionInterest, interest.Role);
        Assert.Equal("Feed.ViewBookingsInterest", interest.LabelKey);
        Assert.False(interest.AllowsCreate);
    }

    [Fact]
    public void Resolve_Bookings_HostDoesNotGetTheInterestSubView()
    {
        var cell = Assert.Single(FeedGroupPolicy.Resolve([FlowOSRoles.Student, FlowOSRoles.Host]), g => g.Id == FeedGroupPolicy.BookingsId);

        Assert.Equal(2, cell.SubViews!.Count);
        Assert.DoesNotContain(cell.SubViews!, v => v.Role == FeedRole.SessionInterest);
    }

    // #6237 (owner ruling 2026-09-30) — «Інтерес» folds into «Обране» as its SECOND sub-view, so the student's ring
    // gains no cell. «Підписки» is the cell's existing content and stays the default (first) view, which is what
    // keeps an existing ?group=favorites link landing where it always did.
    [Fact]
    public void Resolve_Favorites_CarriesTheInterestSubView_AfterTheDefaultFollowsView()
    {
        var cell = Assert.Single(FeedGroupPolicy.Resolve([FlowOSRoles.Student]), g => g.Id == FeedGroupPolicy.FavoritesId);

        Assert.Equal([FeedGroupPolicy.ViewFollows, FeedGroupPolicy.ViewInterest], cell.SubViews!.Select(v => v.ViewId));
        Assert.Equal([FeedRole.Favorites, FeedRole.StudentInterest], cell.SubViews!.Select(v => v.Role));
        Assert.Equal("Feed.ViewFavoritesInterest", cell.SubViews![1].LabelKey);
        Assert.All(cell.SubViews!, v => Assert.False(v.AllowsCreate));
    }

    // The ring is unchanged: folding a sub-view in must not add a cell, which is the whole of the ruling.
    [Fact]
    public void Resolve_Student_HasNoCellOfItsOwnForInterest()
    {
        var ids = FeedGroupPolicy.Resolve([FlowOSRoles.Student]).Select(g => g.Id).ToList();

        Assert.DoesNotContain(ids, id => id.Contains("interest", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(ids.Count, ids.Distinct().Count());
    }

    // The retired id resolves to the Host's «Розклад» first and the Teacher's second; FeedPage takes the first
    // one the actor reaches, and the preferred one is what ResolveAlias names.
    [Fact]
    public void ResolveAlias_Slots_NamesBothRozkladCells_HostFirst()
    {
        Assert.Equal(
            [(FeedGroupPolicy.StudioId, FeedGroupPolicy.ViewAll), (FeedGroupPolicy.ScheduleId, FeedGroupPolicy.ViewAll)],
            FeedGroupPolicy.ResolveAliasCandidates(FeedGroupPolicy.SlotsId, null));
        Assert.Equal((FeedGroupPolicy.StudioId, FeedGroupPolicy.ViewAll), FeedGroupPolicy.ResolveAlias(FeedGroupPolicy.SlotsId, null));
    }

    // #6268 — one parent, so ResolveAlias is a single-candidate case, unlike Slots' two above.
    [Fact]
    public void ResolveAlias_Waitlist_NamesBookingsQueue()
    {
        Assert.Equal(
            [(FeedGroupPolicy.BookingsId, FeedGroupPolicy.ViewQueue)],
            FeedGroupPolicy.ResolveAliasCandidates(FeedGroupPolicy.WaitlistId, null));
        Assert.Equal((FeedGroupPolicy.BookingsId, FeedGroupPolicy.ViewQueue), FeedGroupPolicy.ResolveAlias(FeedGroupPolicy.WaitlistId, null));
    }

    // #6295 — one parent, same shape as Waitlist above: Spaces was Teacher-only, never a Host cell.
    [Fact]
    public void ResolveAlias_Spaces_NamesScheduleSpaces()
    {
        Assert.Equal(
            [(FeedGroupPolicy.ScheduleId, FeedGroupPolicy.ViewSpaces)],
            FeedGroupPolicy.ResolveAliasCandidates(FeedGroupPolicy.SpacesId, null));
        Assert.Equal((FeedGroupPolicy.ScheduleId, FeedGroupPolicy.ViewSpaces), FeedGroupPolicy.ResolveAlias(FeedGroupPolicy.SpacesId, null));
    }

    // #6296 — «Запити» and «Оренда приміщень» fold into «Студії» as sub-views (component-canon §6a-subview,
    // the same-JOB basis rather than Абонементи's same-subject one). Default first, per the operator's
    // next-move: «Оренда приміщень» carries the accept/decline action and the only badge of the two.
    [Fact]
    public void Resolve_TeacherStudioRelations_CarriesLeasesAndSentSubViews()
    {
        var cell = Assert.Single(FeedGroupPolicy.Resolve([FlowOSRoles.Student, FlowOSRoles.Teacher]), g => g.Id == FeedGroupPolicy.StudioRelationsId);

        Assert.NotNull(cell.SubViews);
        Assert.Equal([FeedGroupPolicy.ViewLeases, FeedGroupPolicy.ViewSent], cell.SubViews!.Select(v => v.ViewId));
        Assert.Equal([FeedRole.LeasedHalls, FeedRole.CollaborationRequests], cell.SubViews!.Select(v => v.Role));
        Assert.All(cell.SubViews!, v => Assert.Equal(FeedGroupPolicy.StudioRelationsId, v.Id));
        Assert.All(cell.SubViews!, v => Assert.False(v.AllowsCreate));
    }

    // #6296 — both retired ids redirect permanently to the merged cell (§6a-subview alias rule): old
    // links and bookmarks (?group=collaboration-requests, ?group=leased-halls) outlive the fold.
    [Fact]
    public void ResolveAlias_CollaborationRequests_NamesStudioRelationsSent()
    {
        Assert.Equal(
            [(FeedGroupPolicy.StudioRelationsId, FeedGroupPolicy.ViewSent)],
            FeedGroupPolicy.ResolveAliasCandidates(FeedGroupPolicy.CollaborationRequestsId, null));
        Assert.Equal(
            (FeedGroupPolicy.StudioRelationsId, FeedGroupPolicy.ViewSent),
            FeedGroupPolicy.ResolveAlias(FeedGroupPolicy.CollaborationRequestsId, null));
    }

    [Fact]
    public void ResolveAlias_LeasedHalls_NamesStudioRelationsLeases()
    {
        Assert.Equal(
            [(FeedGroupPolicy.StudioRelationsId, FeedGroupPolicy.ViewLeases)],
            FeedGroupPolicy.ResolveAliasCandidates(FeedGroupPolicy.LeasedHallsId, null));
        Assert.Equal(
            (FeedGroupPolicy.StudioRelationsId, FeedGroupPolicy.ViewLeases),
            FeedGroupPolicy.ResolveAlias(FeedGroupPolicy.LeasedHallsId, null));
    }

    // #6956 (epic #6941, page-canon §6 rule C) — a retired CATALOGUE feed-group id resolves to a
    // `/settings?active=<id>` redirect so old `?group=<id>` deep links and bookmarks keep working. «Товари»
    // → the `shop` settings category is the first such migration.
    [Fact]
    public void TryResolveCatalogSettingsRedirect_Products_NamesTheShopSettingsCategory()
    {
        Assert.True(FeedGroupPolicy.TryResolveCatalogSettingsRedirect(FeedGroupPolicy.ProductsId, out var activeId));
        Assert.Equal(SettingsTree.Shop, activeId);
    }

    [Theory]
    [InlineData(FeedGroupPolicy.OrdersId)]       // an occurrence cell stays in the feed — not a catalogue
    [InlineData(FeedGroupPolicy.BookingsId)]
    [InlineData("not-a-group")]
    [InlineData(null)]
    public void TryResolveCatalogSettingsRedirect_NonRetiredCatalogue_IsFalse_AndEmpty(string? groupId)
    {
        Assert.False(FeedGroupPolicy.TryResolveCatalogSettingsRedirect(groupId, out var activeId));
        Assert.Equal(string.Empty, activeId);
    }
}
