using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Feed;
using Xunit;

namespace FlowOS.Tests.Component;

// #2902 — the feed ring is CENTRE-ANCHORED: «Актуальне» is the fixed physical centre and default active
// cell in every facet, with the remaining cells ranked by operational frequency and fanned out alternating
// sides outward, so the two busiest cells are its immediate neighbours (one swipe each side). Before this,
// cells came out of Resolve in registration/fold order — Актуальне floated mid-ring flanked by the
// last-folded admin cell (#2506→#2536), and the host hunted for the heart of the feed every session.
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
        var ring = FeedGroupPolicy.Resolve(roles);

        var actualIndex = IndexOf(ring, FeedGroupPolicy.ActualId);
        Assert.Equal(CentreIndex(ring.Count), actualIndex);
    }

    [Fact]
    public void Student_Ring_IsExactlyThreeCells_ActualCentred()
    {
        // ring == dock (#2903): Обране and Досліджуй one swipe each side of Актуальне.
        var ids = FeedGroupPolicy.Resolve(Student).Select(g => g.Id).ToArray();
        Assert.Equal(
            [FeedGroupPolicy.DiscoverId, FeedGroupPolicy.ActualId, FeedGroupPolicy.FavoritesId],
            ids);
    }

    [Fact]
    public void Host_Ring_ImmediateNeighbours_AreTheTierOneCells()
    {
        // Host lives in money and people first — «Оплати»/«Клієнти» flank «Актуальне».
        var ring = FeedGroupPolicy.Resolve(Host);
        var c = IndexOf(ring, FeedGroupPolicy.ActualId);

        var neighbours = new[] { ring[c - 1].Id, ring[c + 1].Id };
        Assert.Contains(FeedGroupPolicy.PaymentsId, neighbours);
        Assert.Contains(FeedGroupPolicy.ClientsId, neighbours);
    }

    [Fact]
    public void Teacher_Ring_ImmediateNeighbours_AreTheTierOneCells()
    {
        // Teacher lives in their own teaching first — «Розклад»/«Нові учні» flank «Актуальне».
        var ring = FeedGroupPolicy.Resolve(Teacher);
        var c = IndexOf(ring, FeedGroupPolicy.ActualId);

        var neighbours = new[] { ring[c - 1].Id, ring[c + 1].Id };
        Assert.Contains(FeedGroupPolicy.ScheduleId, neighbours);
        Assert.Contains(FeedGroupPolicy.NewStudentsId, neighbours);
    }

    [Fact]
    public void Host_Ring_FullSequence_IsTheDeterministicFanOut()
    {
        // The finalized host left/right map (#2902): frequency falls off symmetrically from the centre
        // toward the wrap seam at the back (index 0 / last, which are ring-adjacent).
        var ids = FeedGroupPolicy.Resolve(Host).Select(g => g.Id).ToArray();
        Assert.Equal(
            [
                // #3731 — «Тарифи» (membership-plans) is ranked one tier below «Абонементи», ahead of
                // «Сторінки»/«Сповіщення»/«Досягнення» in the rank list, so it lands in the fan-out here.
                //
                // Cells ranked BEFORE it keep their exact pre-#3731 positions; cells ranked AFTER it do
                // NOT. The fan-out alternates sides by rank INDEX, so inserting one cell mid-list shifts
                // every later index by one and swaps the side it lands on: «Сторінки»/«Досягнення»/
                // «Досліджуй»/«pro-upgrade» move from the left arm to the right, «Сповіщення»/«Практики»/
                // «Обране» the other way. Only an append at the very END of the rank list (#3183's
                // «pro-upgrade») leaves every other cell's position untouched.
                //
                // #4646 — «Оренда» (host-leases) is appended one place BEFORE «pro-upgrade», which stays
                // the last-ranked cell: a lease is proposed occasionally, an upgrade nag is read never.
                // That insertion is still an insertion, so the rule above applies to «pro-upgrade» too —
                // it keeps its rank position and flips arms, from the ring's right seam to its left. Both
                // remain at the wrap seam, which is ring-adjacent, so neither has moved in the reader's
                // hands; every other cell is byte-identical to its pre-#4646 place.
                FeedGroupPolicy.ProUpgradeId, FeedGroupPolicy.FavoritesId, FeedGroupPolicy.PractitionersId,
                FeedGroupPolicy.NotificationsId, FeedGroupPolicy.MembershipPlansId, FeedGroupPolicy.ProductsId,
                FeedGroupPolicy.WaitlistId, FeedGroupPolicy.StudioId, FeedGroupPolicy.ClientsId,
                FeedGroupPolicy.ActualId,
                FeedGroupPolicy.PaymentsId, FeedGroupPolicy.SlotsId, FeedGroupPolicy.BookingsId,
                FeedGroupPolicy.OrdersId, FeedGroupPolicy.MembershipsId, FeedGroupPolicy.ContentId,
                FeedGroupPolicy.AchievementsId, FeedGroupPolicy.DiscoverId, FeedGroupPolicy.HostLeasesId,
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
        Assert.Equal(19, host.Count);   // #3183 «pro-upgrade»; #3731 «membership-plans»; #4646 «Оренда»
        Assert.Contains(FeedGroupPolicy.ProUpgradeId, host);
        Assert.Contains(FeedGroupPolicy.HostLeasesId, host);
        Assert.Contains(FeedGroupPolicy.ActualId, host);
        Assert.Contains(FeedGroupPolicy.StudioId, host);
        Assert.Contains(FeedGroupPolicy.NotificationsId, host);
        Assert.Contains(FeedGroupPolicy.PractitionersId, host);
        Assert.DoesNotContain(FeedGroupPolicy.ScheduleId, host); // teacher-only, absent for host
    }

    private static int IndexOf(IReadOnlyList<FeedGroupDescriptor> ring, string id)
    {
        for (var i = 0; i < ring.Count; i++)
            if (ring[i].Id == id)
                return i;
        return -1;
    }
}
