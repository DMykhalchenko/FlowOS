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

        // 13 cells, no «Актуальне» (Student absent here), so «Розклад» — the teacher's lowest-rank cell —
        // is the centre, with frequency fanning outward (TeacherRankOrder).
        Assert.Equal(13, groups.Count);
        Assert.Equal(
            [
                FeedGroupPolicy.AchievementsId, FeedGroupPolicy.MembershipsId, FeedGroupPolicy.OrdersId,
                FeedGroupPolicy.BookingsId, FeedGroupPolicy.ClientsId, FeedGroupPolicy.SpacesId,
                FeedGroupPolicy.ScheduleId,
                FeedGroupPolicy.NewStudentsId, FeedGroupPolicy.PaymentsId, FeedGroupPolicy.SlotsId,
                FeedGroupPolicy.WaitlistId, FeedGroupPolicy.ProductsId, FeedGroupPolicy.ContentId,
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
    }

    [Fact]
    public void Resolve_Host_CentresPayments_AndKeepsBlockContract()
    {
        var groups = FeedGroupPolicy.Resolve([FlowOSRoles.Host]);
        var ids = groups.Select(g => g.Id).ToArray();

        // 14 cells (#3183 added «pro-upgrade»), no «Актуальне» here, so «Оплати» — the host's
        // highest-frequency cell — is the centre, «Клієнти»/«Заняття» flanking it, frequency fanning outward
        // (HostRankOrder). «pro-upgrade» is ranked LAST, so the fan-out appends it at the tail — every other
        // cell keeps its exact pre-#3183 position (shown only to a non-Pro studio; the store drops it for Pro).
        Assert.Equal(14, groups.Count);
        Assert.Equal(
            [
                FeedGroupPolicy.PractitionersId, FeedGroupPolicy.NotificationsId, FeedGroupPolicy.MembershipsId,
                FeedGroupPolicy.OrdersId, FeedGroupPolicy.BookingsId, FeedGroupPolicy.SlotsId,
                FeedGroupPolicy.PaymentsId,
                FeedGroupPolicy.ClientsId, FeedGroupPolicy.StudioId, FeedGroupPolicy.WaitlistId,
                FeedGroupPolicy.ProductsId, FeedGroupPolicy.ContentId, FeedGroupPolicy.AchievementsId,
                FeedGroupPolicy.ProUpgradeId,
            ],
            ids);

        // «Студія» allows create (event types); «Клієнти» does NOT (#3223 — the «Додати подію» menu creates
        // a class, not a client; see the teacher test).
        Assert.True(groups.Single(g => g.Id == FeedGroupPolicy.StudioId).AllowsCreate);
        Assert.False(groups.Single(g => g.Id == FeedGroupPolicy.ClientsId).AllowsCreate);
        Assert.False(groups.Single(g => g.Id == FeedGroupPolicy.PaymentsId).AllowsCreate);
        Assert.False(groups.Single(g => g.Id == FeedGroupPolicy.NotificationsId).AllowsCreate);

        // «Сповіщення»/«Практики» are HOST-only — present here, absent for the teacher (#2514/#2543).
        Assert.Contains(groups, g => g.Id == FeedGroupPolicy.NotificationsId);
        Assert.Contains(groups, g => g.Id == FeedGroupPolicy.PractitionersId);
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

        Assert.Equal(20, ids.Count);   // #3183 — +1 for «pro-upgrade» (Host descriptor)
        Assert.Equal(20, ids.Distinct().Count());
        Assert.Equal(FeedGroupPolicy.ActualId, ids[(ids.Count - 1) / 2]); // «Актуальне» at the physical centre
    }

    [Fact]
    public void Resolve_NoFacetRoles_YieldsEmpty()
    {
        Assert.Empty(FeedGroupPolicy.Resolve([]));
    }
}
