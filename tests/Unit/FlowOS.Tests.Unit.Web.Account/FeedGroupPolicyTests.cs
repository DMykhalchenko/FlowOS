using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Feed;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

// #2902 — Resolve returns the ring CENTRE-ANCHORED: the lowest-rank present cell (the facet anchor,
// «Актуальне» when Student is in the set) sits at the physical centre, and the rest fan out alternating
// sides outward by operational-frequency rank. The per-role WHICH-cells-resolve contract (counts,
// AllowsCreate, host-only membership) is unchanged; only their ORDER is. These single-role calls exercise
// the pure function's facet blocks directly — production always includes Student (see the [Student, …]
// centre = «Актуальне» invariant covered by FeedGroupOrderTests).
public sealed class FeedGroupPolicyTests
{
    [Fact]
    public void Resolve_StudentOnly_YieldsActualCentred()
    {
        var groups = FeedGroupPolicy.Resolve([FlowOSRoles.Student]);

        // Three cells (ring == dock, #2903): «Актуальне» centred, «Обране»/«Досліджуй» one swipe each side.
        Assert.Equal(
            [FeedGroupPolicy.DiscoverId, FeedGroupPolicy.ActualId, FeedGroupPolicy.FavoritesId],
            groups.Select(g => g.Id).ToArray());
        Assert.False(groups.Single(g => g.Id == FeedGroupPolicy.FavoritesId).AllowsCreate);
    }

    [Fact]
    public void Resolve_Teacher_CentresSchedule_AndKeepsBlockContract()
    {
        var groups = FeedGroupPolicy.Resolve([FlowOSRoles.Teacher]);
        var ids = groups.Select(g => g.Id).ToArray();

        // 14 cells (#3731 added «Тарифи»), no «Актуальне» (Student absent here), so «Розклад» — the
        // teacher's lowest-rank cell — is the centre, with frequency fanning outward (TeacherRankOrder).
        //
        // «Тарифи» is inserted MID-LIST (below «Абонементи»), so cells ranked before it keep their exact
        // positions while every cell ranked after it swaps arms: the fan-out alternates sides by rank
        // index, and one insertion shifts every later index by one. Here that is «Зміст»/«Досягнення»,
        // which trade the head for the tail.
        Assert.Equal(14, groups.Count);
        Assert.Equal(
            [
                FeedGroupPolicy.ContentId, FeedGroupPolicy.MembershipsId, FeedGroupPolicy.OrdersId,
                FeedGroupPolicy.BookingsId, FeedGroupPolicy.ClientsId, FeedGroupPolicy.SpacesId,
                FeedGroupPolicy.ScheduleId,
                FeedGroupPolicy.NewStudentsId, FeedGroupPolicy.PaymentsId, FeedGroupPolicy.SlotsId,
                FeedGroupPolicy.WaitlistId, FeedGroupPolicy.ProductsId, FeedGroupPolicy.MembershipPlansId,
                FeedGroupPolicy.AchievementsId,
            ],
            ids);

        // Create affordances: «Розклад» allows create (the CreateMenu's event types). «Клієнти» does NOT
        // (#3223): the feed's only create trigger is «Додати подію», which creates a CLASS — never a client —
        // so a roster must not carry it.
        Assert.True(groups.Single(g => g.Id == FeedGroupPolicy.ScheduleId).AllowsCreate);
        Assert.False(groups.Single(g => g.Id == FeedGroupPolicy.ClientsId).AllowsCreate);
        Assert.False(groups.Single(g => g.Id == FeedGroupPolicy.SpacesId).AllowsCreate);
        Assert.False(groups.Single(g => g.Id == FeedGroupPolicy.ContentId).AllowsCreate);
        Assert.False(groups.Single(g => g.Id == FeedGroupPolicy.ProductsId).AllowsCreate);

        // «Сповіщення»/«Практики» stay HOST-only — a teacher never sees them (#2514/#2543).
        Assert.DoesNotContain(groups, g => g.Id == FeedGroupPolicy.NotificationsId);
        Assert.DoesNotContain(groups, g => g.Id == FeedGroupPolicy.PractitionersId);
        Assert.DoesNotContain(groups, g => g.Id == FeedGroupPolicy.StudioId);
        // «Оренда» is host-only for the same reason (#4646): leasing out the venue's space is the
        // studio's act, and a Teacher facet on the same tenant must not acquire it silently.
        Assert.DoesNotContain(groups, g => g.Id == FeedGroupPolicy.HostLeasesId);
    }

    [Fact]
    public void Resolve_Host_CentresPayments_AndKeepsBlockContract()
    {
        var groups = FeedGroupPolicy.Resolve([FlowOSRoles.Host]);
        var ids = groups.Select(g => g.Id).ToArray();

        // 16 cells (#3183 added «pro-upgrade», #3731 «Тарифи», #4646 «Оренда»), no «Актуальне» here, so
        // «Оплати» — the host's highest-frequency cell — is the centre, «Клієнти»/«Заняття» flanking it,
        // frequency fanning outward (HostRankOrder). «Тарифи» ranks one tier below «Абонементи»;
        // «pro-upgrade» stays ranked LAST (shown only to a non-Pro studio; the store drops it for Pro).
        //
        // «Тарифи» is inserted MID-LIST, so cells ranked before it (Оплати…Абонементи) keep their exact
        // positions while every cell ranked after it swaps arms — the fan-out alternates sides by rank
        // index, and one insertion shifts every later index by one: «Зміст»/«Досягнення»/«pro-upgrade»
        // move to the head, «Сповіщення»/«Практики» to the tail.
        //
        // #4646 — «Оренда» is appended one place BEFORE «pro-upgrade», which is still an insertion for
        // that one cell: it keeps its rank and swaps arms again, head → tail, while «Оренда» takes the
        // head it vacated. Both sit at the wrap seam, which is ring-adjacent, so neither moves in the
        // reader's hands; every other cell is byte-identical to its pre-#4646 place.
        Assert.Equal(16, groups.Count);
        Assert.Equal(
            [
                FeedGroupPolicy.HostLeasesId, FeedGroupPolicy.AchievementsId, FeedGroupPolicy.ContentId,
                FeedGroupPolicy.MembershipsId, FeedGroupPolicy.OrdersId, FeedGroupPolicy.BookingsId,
                FeedGroupPolicy.SlotsId,
                FeedGroupPolicy.PaymentsId,
                FeedGroupPolicy.ClientsId, FeedGroupPolicy.StudioId, FeedGroupPolicy.WaitlistId,
                FeedGroupPolicy.ProductsId, FeedGroupPolicy.MembershipPlansId, FeedGroupPolicy.NotificationsId,
                FeedGroupPolicy.PractitionersId, FeedGroupPolicy.ProUpgradeId,
            ],
            ids);

        // «Студія» allows create (event types); «Клієнти» does NOT (#3223 — the «Додати подію» menu creates
        // a class, not a client; see the teacher test).
        Assert.True(groups.Single(g => g.Id == FeedGroupPolicy.StudioId).AllowsCreate);
        Assert.False(groups.Single(g => g.Id == FeedGroupPolicy.ClientsId).AllowsCreate);
        Assert.False(groups.Single(g => g.Id == FeedGroupPolicy.PaymentsId).AllowsCreate);
        Assert.False(groups.Single(g => g.Id == FeedGroupPolicy.NotificationsId).AllowsCreate);
        // «Тарифи» carries no create trigger either (#3731): the cell's own affordance routes to the plan
        // form, not to the CreateMenu's event-creation sheet.
        Assert.False(groups.Single(g => g.Id == FeedGroupPolicy.MembershipPlansId).AllowsCreate);
        // «Оренда» likewise (#4646): its create trigger routes to the propose FORM — a proposal takes
        // four arguments, which the event-creation sheet cannot express.
        Assert.False(groups.Single(g => g.Id == FeedGroupPolicy.HostLeasesId).AllowsCreate);

        // «Сповіщення»/«Практики» are HOST-only — present here, absent for the teacher (#2514/#2543).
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
        // «Досягнення» is resolved through the same single OR conditional, for the same reason (#2506).
        Assert.Single(groups, g => g.Id == FeedGroupPolicy.AchievementsId);
        Assert.Single(groups, g => g.Id == FeedGroupPolicy.ContentId);
        Assert.Single(groups, g => g.Id == FeedGroupPolicy.ProductsId);
        Assert.Single(groups, g => g.Id == FeedGroupPolicy.WaitlistId);
        Assert.Single(groups, g => g.Id == FeedGroupPolicy.OrdersId);
        Assert.Single(groups, g => g.Id == FeedGroupPolicy.MembershipsId);
        Assert.Single(groups, g => g.Id == FeedGroupPolicy.SlotsId);
        Assert.Single(groups, g => g.Id == FeedGroupPolicy.BookingsId);
    }

    [Fact]
    public void Resolve_AllFacets_CentresActual_AndPreservesInventory()
    {
        // A degenerate combination (roles never mix in production); it guards that the fan-out drops no cell
        // and still centres «Актуальне» when it is present. HostRankOrder wins (Host present), and the three
        // teacher-only cells absent from it are appended, not dropped.
        var groups = FeedGroupPolicy.Resolve([FlowOSRoles.Student, FlowOSRoles.Teacher, FlowOSRoles.Host]);
        var ids = groups.Select(g => g.Id).ToList();

        // #3183 +1 «pro-upgrade» (Host descriptor); #3731 +1 «Тарифи»; #4646 +1 «Оренда» (Host-only).
        Assert.Equal(22, ids.Count);
        Assert.Equal(22, ids.Distinct().Count());
        Assert.Equal(FeedGroupPolicy.ActualId, ids[(ids.Count - 1) / 2]); // «Актуальне» at the physical centre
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
}
