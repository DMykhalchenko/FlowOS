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
                // #3183 — «Розблокувати Pro» is ranked LAST (lowest frequency), so the fan-out places it at
                // the back seam (index 0, ring-adjacent to «Обране» at the tail). Every other cell keeps its
                // exact pre-#3183 position relative to «Актуальне» — appending, not inserting, is what makes
                // that true. (Resolve is pure and lists all cells; the store shows this one only to a non-Pro
                // studio, so a Pro studio's actual ring is this sequence minus «pro-upgrade».)
                FeedGroupPolicy.ProUpgradeId,
                FeedGroupPolicy.DiscoverId, FeedGroupPolicy.AchievementsId, FeedGroupPolicy.ContentId,
                FeedGroupPolicy.ProductsId, FeedGroupPolicy.WaitlistId, FeedGroupPolicy.StudioId,
                FeedGroupPolicy.ClientsId,
                FeedGroupPolicy.ActualId,
                FeedGroupPolicy.PaymentsId, FeedGroupPolicy.SlotsId, FeedGroupPolicy.BookingsId,
                FeedGroupPolicy.OrdersId, FeedGroupPolicy.MembershipsId, FeedGroupPolicy.NotificationsId,
                FeedGroupPolicy.PractitionersId, FeedGroupPolicy.FavoritesId,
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
        Assert.Equal(17, host.Count);   // #3183 — +1 for «pro-upgrade» (shown only to a non-Pro studio)
        Assert.Contains(FeedGroupPolicy.ProUpgradeId, host);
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
