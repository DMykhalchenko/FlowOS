using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Feed;
using Xunit;

namespace FlowOS.Tests.Component;

// #2902 — the feed ring is CENTRE-ANCHORED: «Актуальне» is the fixed physical centre and default active
// cell in every facet, with the remaining cells ranked by operational frequency and fanned out alternating
// sides outward, so the two busiest cells are its immediate neighbours (one swipe each side). Before this,
// cells came out of Resolve in registration/fold order — Актуальне floated mid-ring flanked by the
// last-folded admin cell (#2506→#2536), and the host hunted for the heart of the feed every session.
//
// #7184 removed the two-level grouping (component-canon §6a-group superseded): every role's ring is one
// flat ring, so the law applies to every feed group directly and each role's full sequence is pinned below.
public sealed class FeedGroupOrderTests
{
    private static readonly string[] Student = [FlowOSRoles.Student];
    private static readonly string[] Teacher = [FlowOSRoles.Student, FlowOSRoles.Teacher];
    private static readonly string[] Host = [FlowOSRoles.Student, FlowOSRoles.Host];

    // The centre index of a fanned-out ring of N cells (odd → the middle; even → the lower-middle, since
    // the anchor keeps one more cell on its right than its left).
    private static int CentreIndex(int count) => (count - 1) / 2;

    [Fact]
    public void Actual_IsThePhysicalCentre_Student() => AssertActualCentred(Student);

    [Fact]
    public void Actual_IsThePhysicalCentre_Teacher() => AssertActualCentred(Teacher);

    [Fact]
    public void Actual_IsThePhysicalCentre_Host() => AssertActualCentred(Host);

    private static void AssertActualCentred(string[] roles)
    {
        var ids = Ids(roles);

        var actualIndex = Array.IndexOf(ids, FeedGroupPolicy.ActualId);
        Assert.Equal(CentreIndex(ids.Length), actualIndex);
    }

    private static string[] Ids(string[] roles) => [.. FeedGroupPolicy.Resolve(roles).Select(g => g.Id)];

    [Fact]
    public void Student_Ring_IsFourCells_ActualCentred()
    {
        // ring == dock (#2903), now four (#5246 adds «Навчання» at rank 1, immediately right of Актуальне):
        // Навчання and Discover fan out RIGHT (ranks 1, 3), Обране fans out LEFT (rank 2) — FanOutFromCentre's
        // odd-index-right/even-index-left rule applied to StudentRankOrder.
        var ids = FeedGroupPolicy.Resolve(Student).Select(g => g.Id).ToArray();
        Assert.Equal(
            [FeedGroupPolicy.FavoritesId, FeedGroupPolicy.ActualId, FeedGroupPolicy.EnrollmentsId, FeedGroupPolicy.DiscoverId],
            ids);
    }

    [Fact]
    public void Host_Ring_ImmediateNeighbours_AreTheTierOneCells()
    {
        // Host lives in money and people first, so «Оплати»/«Клієнти» flank «Актуальне» — the #2902 promise.
        var ids = Ids(Host);
        var c = Array.IndexOf(ids, FeedGroupPolicy.ActualId);

        Assert.Equal(
            [FeedGroupPolicy.ClientsId, FeedGroupPolicy.PaymentsId],
            [ids[c - 1], ids[c + 1]]);
    }

    [Fact]
    public void Teacher_Ring_ImmediateNeighbours_AreTheTierOneCells()
    {
        // Same law, different answer from the same rank list: a teacher lives in «Розклад» and «Учні»
        // (#4953 restored «Учні» to rank 2).
        var ids = Ids(Teacher);
        var c = Array.IndexOf(ids, FeedGroupPolicy.ActualId);

        Assert.Equal(
            [FeedGroupPolicy.NewStudentsId, FeedGroupPolicy.ScheduleId],
            [ids[c - 1], ids[c + 1]]);
    }

    [Fact]
    public void Teacher_Ring_FullSequence_IsOneFlatFanOut()
    {
        // #7184 — no sections: eight cells in one ring, «Актуальне» centred (index 3), frequency falling
        // off toward the wrap seam. Resolve gives the same answer the store's Arrange does.
        Assert.Equal(
            [
                FeedGroupPolicy.StudioRelationsId, FeedGroupPolicy.BookingsId, FeedGroupPolicy.NewStudentsId,
                FeedGroupPolicy.ActualId,
                FeedGroupPolicy.ScheduleId, FeedGroupPolicy.PaymentsId, FeedGroupPolicy.FavoritesId, FeedGroupPolicy.TrustId,
            ],
            Ids(Teacher));
    }

    [Fact]
    public void EveryRole_Ring_IsFlat_OneEntryPerCell_NoDuplicates()
    {
        // #7184 — the flat-result assertion per role: one entry per feed group, each id once, and the
        // order is exactly what Arrange makes of the same ids (nothing is regrouped on the way out).
        foreach (var roles in new[] { Student, Teacher, Host })
        {
            var ids = Ids(roles);
            Assert.Equal(ids.Length, ids.Distinct().Count());
            Assert.Equal(ids, FeedGroupPolicy.Arrange(ids, roles));
        }
    }

    [Fact]
    public void ASubset_IsFannedFromTheSurvivingCells_NotFromTheFacetInventory()
    {
        // Resolve says what a FACET could see; the store binds only what an ACTOR can be given, dropping
        // every cell whose tenant/Pro guard fails (a dependent teacher with no tenant keeps six of eight).
        // The layout is a function of the surviving ids, so the anchor stays centred and no gap is left.
        var bound = new[]
        {
            FeedGroupPolicy.ActualId, FeedGroupPolicy.DiscoverId, FeedGroupPolicy.FavoritesId,
            FeedGroupPolicy.ScheduleId, FeedGroupPolicy.StudioRelationsId, FeedGroupPolicy.NewStudentsId,
        };

        var placed = FeedGroupPolicy.Arrange(bound, Teacher);

        Assert.Equal(bound.Length, placed.Count);
        Assert.Equal(bound.Order(), placed.Order());
        Assert.Equal(CentreIndex(placed.Count), placed.ToList().IndexOf(FeedGroupPolicy.ActualId));
    }

    [Fact]
    public void Host_Ring_FullSequence_IsOneFlatFanOut()
    {
        // The finalized host map: sections fanned around the anchor (#2902, now over sections), each
        // section's cells contiguous behind it in rank order (#4800).
        var ids = FeedGroupPolicy.Resolve(Host).Select(g => g.Id).ToArray();
        Assert.Equal(
            [
                // #7184 — one flat ring of eleven (10 without Pro, «Замовлення» being Pro-gated): «Актуальне»
                // centred (index 5), the rest fanned out by HostRankOrder, alternating sides. Odd ranks go
                // right (payments, studio, orders, notifications, favorites), even ranks left and reversed
                // so the left arm also reads centre-outward (clients, bookings, memberships, practitioners,
                // host-leases). «Оренда» is the lowest-frequency cell and sits on the far left of the seam.
                FeedGroupPolicy.HostLeasesId, FeedGroupPolicy.PractitionersId, FeedGroupPolicy.MembershipsId,
                FeedGroupPolicy.BookingsId, FeedGroupPolicy.ClientsId,
                FeedGroupPolicy.ActualId,
                FeedGroupPolicy.PaymentsId, FeedGroupPolicy.StudioId, FeedGroupPolicy.OrdersId,
                FeedGroupPolicy.NotificationsId, FeedGroupPolicy.FavoritesId,
            ],
            ids);
    }

    [Fact]
    public void Order_IsStable_AcrossCalls()
    {
        var first = FeedGroupPolicy.Resolve(Host).Select(g => g.Id).ToArray();
        var second = FeedGroupPolicy.Resolve(Host).Select(g => g.Id).ToArray();
        Assert.Equal(first, second);
    }

    [Fact]
    public void FanOut_DropsNoCell_AndAddsNone()
    {
        // Reordering must preserve the exact resolved inventory — the fan-out only rearranges.
        var host = FeedGroupPolicy.Resolve(Host).Select(g => g.Id).ToHashSet();
        // #3183 «pro-upgrade»; #3731 «membership-plans»; #4646 «Оренда»; #5243 «Шляхи»; #6136 removed
        // «Навчання»/«Досліджуй» (21 → 19); #6267 folded «membership-plans» into «Абонементи» (19 → 18);
        // #6269 folded «slots» into «Розклад» (18 → 17); #6268 folded «waitlist» into «Бронювання» (17 → 16);
        // #6490 retired «pro-upgrade» as a ring cell entirely (moved to FlowAccountMenu), 16 → 15.
        // #6945 hid «Досягнення» until #6274, 15 → 14.
        // #6956 retired «Товари» as a feed cell (shop catalogue → the `shop` settings category), 14 → 13.
        // #6954 moved «Сторінки»/«Шляхи» to settings, 13 → 11.
        Assert.Equal(11, host.Count);
        Assert.DoesNotContain(FeedGroupPolicy.ProUpgradeId, host);
        Assert.Contains(FeedGroupPolicy.HostLeasesId, host);
        Assert.DoesNotContain(FeedGroupPolicy.LearningPathsId, host); // #6954 — settings catalogue now
        Assert.DoesNotContain(FeedGroupPolicy.ContentId, host);       // #6954 — settings catalogue now
        Assert.DoesNotContain(FeedGroupPolicy.EnrollmentsId, host); // #6136 — student-only now
        Assert.DoesNotContain(FeedGroupPolicy.DiscoverId, host);    // #6136 — student-only now
        Assert.Contains(FeedGroupPolicy.ActualId, host);
        Assert.Contains(FeedGroupPolicy.StudioId, host);
        Assert.Contains(FeedGroupPolicy.NotificationsId, host);
        Assert.Contains(FeedGroupPolicy.PractitionersId, host);
        Assert.DoesNotContain(FeedGroupPolicy.ScheduleId, host); // teacher-only, absent for host
    }

}
