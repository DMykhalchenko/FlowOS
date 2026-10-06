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
// #4800 moved the law up a level WITHOUT changing it. A practitioner ring past ~7 cells is two rings
// (component-canon §6a-group), so «Актуальне» is now the centre of the TOP ring — of the section cells,
// not of every feed group — and the tier-one neighbours are the sections holding the tier-one cells.
// A short ring (the student's three, #2903) never sections and is asserted here exactly as before, which
// is the point: grouping is what a ring grows into, so the flat case must stay literally untouched.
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
        var top = TopRing(FeedGroupPolicy.Resolve(roles));

        var actualIndex = Array.IndexOf(top, FeedGroupPolicy.ActualId);
        Assert.Equal(CentreIndex(top.Length), actualIndex);
    }

    // The TOP ring: one entry per section (its id) or per section-less cell (its own id), in the order
    // Resolve emits them — which is the order the ring adapter reconstructs the top level from.
    private static string[] TopRing(IReadOnlyList<FeedGroupDescriptor> ring)
    {
        var top = new List<string>();
        foreach (var d in ring)
        {
            var key = d.SectionId ?? d.Id;
            if (top.Count == 0 || top[^1] != key)
                top.Add(key);
        }

        return [.. top];
    }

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
        // Host lives in money and people first, so the sections HOLDING «Оплати»/«Клієнти» flank
        // «Актуальне» — the #2902 promise, one level up. A section's rank is its best cell's rank, which
        // is what makes this hold without a second hand-maintained list.
        var top = TopRing(FeedGroupPolicy.Resolve(Host));
        var c = Array.IndexOf(top, FeedGroupPolicy.ActualId);

        var neighbours = new[] { top[c - 1], top[c + 1] };
        Assert.Contains(FeedGroupPolicy.SectionMoney, neighbours);
        Assert.Contains(FeedGroupPolicy.SectionPeople, neighbours);
    }

    [Fact]
    public void Teacher_Ring_ImmediateNeighbours_AreTheTierOneCells()
    {
        // Same law, different answer, from the same rank list: a teacher lives in «Розклад», so
        // «Заняття» flanks the anchor. The other neighbour is «Люди» again, not «Фінанси»: #4953 restored
        // «Учні» to TeacherRankOrder rank 2 (both its writers are reachable now — see FeedGroupPolicy.cs),
        // which gives People back its rank-2 best cell, ahead of Money's rank 4 — the #4908 swap this
        // test used to assert is undone.
        var top = TopRing(FeedGroupPolicy.Resolve(Teacher));
        var c = Array.IndexOf(top, FeedGroupPolicy.ActualId);

        var neighbours = new[] { top[c - 1], top[c + 1] };
        Assert.Contains(FeedGroupPolicy.SectionClasses, neighbours);
        Assert.Contains(FeedGroupPolicy.SectionPeople, neighbours);
    }

    [Fact]
    public void Host_TopRing_IsFiveCells_AnchorCentredBetweenSections()
    {
        // The acceptance the issue was filed for: 19 cells on one ring became 5 on the top one, so no
        // cell is more than one descent plus a few ratchets away, where «Клієнти» used to be eight.
        Assert.Equal(
            [
                FeedGroupPolicy.SectionCommunity, FeedGroupPolicy.SectionPeople,
                FeedGroupPolicy.ActualId,
                FeedGroupPolicy.SectionMoney, FeedGroupPolicy.SectionClasses,
            ],
            TopRing(FeedGroupPolicy.Resolve(Host)));
    }

    [Fact]
    public void Teacher_TopRing_IsFiveCells_AnchorCentredBetweenSections()
    {
        // #4953 restored «Учні» (rank 2 in TeacherRankOrder) now that both writers to
        // relationships.teacher_student_edges are reachable — People's best-ranked cell is «Учні» again
        // at rank 2, ahead of Money's rank 4, so People and Money swap back to the pre-#4908 sides.
        Assert.Equal(
            [
                FeedGroupPolicy.SectionCommunity, FeedGroupPolicy.SectionPeople,
                FeedGroupPolicy.ActualId,
                FeedGroupPolicy.SectionClasses, FeedGroupPolicy.SectionMoney,
            ],
            TopRing(FeedGroupPolicy.Resolve(Teacher)));
    }

    [Fact]
    public void Student_Ring_DeclaresNoSections_AndStaysFlat()
    {
        // Under the threshold nothing is sectioned, so the ring the student has always had is the ring
        // they still have — asserted on the DATA (every SectionId null), not merely on the order, so a
        // future taxonomy edit that started grouping three cells fails here rather than in someone's face.
        var ring = FeedGroupPolicy.Resolve(Student);
        Assert.All(ring, g => Assert.Null(g.SectionId));
        Assert.True(ring.Count <= FeedGroupPolicy.GroupingThreshold);
    }

    [Fact]
    public void ASubsetUnderTheThreshold_IsNotSectioned_EvenWhenTheFacetResolvesMany()
    {
        // #4800 review, the defect this method exists for. Resolve says what a FACET could see; the store
        // binds only what an ACTOR can be given, dropping every cell whose tenant/Pro guard fails. A
        // dependent teacher with no tenant of their own keeps six of seventeen — and deciding the layout
        // on the seventeen sectioned the six, putting «Обране» a descent away THROUGH the threshold that
        // exists to stop exactly that. So the layout is a function of the surviving ids, not of the facet.
        var bound = new[]
        {
            FeedGroupPolicy.ActualId, FeedGroupPolicy.DiscoverId, FeedGroupPolicy.FavoritesId,
            FeedGroupPolicy.ScheduleId, FeedGroupPolicy.StudioRelationsId, FeedGroupPolicy.NewStudentsId,
        };

        var placed = FeedGroupPolicy.Arrange(bound, Teacher);

        Assert.All(placed, p => Assert.Null(p.SectionId));
        Assert.Equal(bound.Length, placed.Count);

        // The control: the SAME facet, given its full inventory, does section — so the assertion above
        // is about the subset, not about a policy that never sections anything.
        Assert.Contains(FeedGroupPolicy.Resolve(Teacher), g => g.SectionId is not null);

        // And the anchor law still holds on the short ring, which is the thing the subset was losing.
        var ids = placed.Select(p => p.Id).ToArray();
        Assert.Equal(CentreIndex(ids.Length), Array.IndexOf(ids, FeedGroupPolicy.ActualId));
    }

    [Fact]
    public void Arrange_OverTheThreshold_Sections_AndKeepsTheAnchorOnTheTopRing()
    {
        // The other half of the same contract: given a real long set, Arrange must section it — otherwise
        // the test above passes for a policy that simply never groups.
        var placed = FeedGroupPolicy.Arrange(
            [.. FeedGroupPolicy.Resolve(Host).Select(g => g.Id)], Host);

        Assert.Contains(placed, p => p.SectionId is not null);
        Assert.Null(placed.Single(p => p.Id == FeedGroupPolicy.ActualId).SectionId);
    }

    [Fact]
    public void EverySectionedCell_IsContiguousWithItsOwnSection()
    {
        // The adapter reconstructs both levels from this one flat list, so a section's cells must never
        // be interleaved with another's — that is the invariant the whole two-level render rests on.
        foreach (var roles in new[] { Teacher, Host })
        {
            var seen = new HashSet<string>();
            string? previous = null;
            foreach (var d in FeedGroupPolicy.Resolve(roles))
            {
                var key = d.SectionId ?? d.Id;
                if (key != previous)
                    Assert.True(seen.Add(key), $"section {key} reappears after {previous}");
                previous = key;
            }
        }
    }

    [Fact]
    public void Host_Ring_FullSequence_IsTheDeterministicFanOut()
    {
        // The finalized host map: sections fanned around the anchor (#2902, now over sections), each
        // section's cells contiguous behind it in rank order (#4800).
        var ids = FeedGroupPolicy.Resolve(Host).Select(g => g.Id).ToArray();
        Assert.Equal(
            [
                // #3731 — «Види абонементів» (membership-plans) is ranked one tier below «Абонементи», ahead of
                // «Сторінки»/«Повідомлення»/«Досягнення» in the rank list, so it lands in the fan-out here.
                //
                // Cells ranked BEFORE it keep their exact pre-#3731 positions; cells ranked AFTER it do
                // NOT. The fan-out alternates sides by rank INDEX, so inserting one cell mid-list shifts
                // every later index by one and swaps the side it lands on: «Сторінки»/«Досягнення»/
                // «Досліджуйте»/«pro-upgrade» move from the left arm to the right, «Повідомлення»/«Практики»/
                // «Обране» the other way. Only an append at the very END of the rank list (#3183's
                // «pro-upgrade») leaves every other cell's position untouched.
                //
                // #4646 — «Оренда» (host-leases) is appended one place BEFORE «pro-upgrade», which stays
                // the last-ranked cell: a lease is proposed occasionally, an upgrade nag is read never.
                // That insertion is still an insertion, so the rule above applies to «pro-upgrade» too —
                // it keeps its rank position and flips arms, from the ring's right seam to its left. Both
                // remain at the wrap seam, which is ring-adjacent, so neither has moved in the reader's
                // hands; every other cell is byte-identical to its pre-#4646 place.
                // Both levels are visible in this one sequence: sections in top-ring order, and inside
                // each of them its own cells in plain rank order (a section has no anchor to be
                // symmetric about, so nothing is fanned at this level — §6a-group).
                //
                // «Оренда» sits last in «Заняття» for the reason it sat at the wrap seam before (#4646):
                // it is the lowest-frequency cell of the section it belongs to. «pro-upgrade» used to
                // close «Фінанси» for the same reason (#3183); #6490 retired it as a ring cell entirely
                // (moved to FlowAccountMenu), so «Фінанси» simply ends at «Абонементи» now.
                FeedGroupPolicy.ContentId, FeedGroupPolicy.FavoritesId,
                FeedGroupPolicy.ClientsId, FeedGroupPolicy.NotificationsId, FeedGroupPolicy.PractitionersId,
                FeedGroupPolicy.ActualId,
                // #6956 — «Товари» retired as a feed cell (shop catalogue → the `shop` settings category),
                // so «Фінанси» is «Оплати» → «Замовлення» → «Абонементи».
                FeedGroupPolicy.PaymentsId, FeedGroupPolicy.OrdersId,
                FeedGroupPolicy.MembershipsId,
                // #5243 — «Шляхи» ranked directly after «Сторінки» in HostRankOrder (its nearest neighbour
                // by subject), which is a WORSE rank than Slots/Studio/Bookings (all ranked before
                // Content) but a BETTER one than HostLeases (ranked at the section's own tail before
                // pro-upgrade) — so within «Заняття» it lands here, last before «Оренда». #6136 removed
                // «Навчання» from HostRankOrder entirely (Resolve no longer emits EnrollmentsId for a
                // Host facet at all), so «Шляхи» is now the section's own last-but-one cell rather than
                // second-to-last.
                FeedGroupPolicy.StudioId, FeedGroupPolicy.BookingsId,
                FeedGroupPolicy.LearningPathsId, FeedGroupPolicy.HostLeasesId,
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
        Assert.Equal(13, host.Count);
        Assert.DoesNotContain(FeedGroupPolicy.ProUpgradeId, host);
        Assert.Contains(FeedGroupPolicy.HostLeasesId, host);
        Assert.Contains(FeedGroupPolicy.LearningPathsId, host);
        Assert.DoesNotContain(FeedGroupPolicy.EnrollmentsId, host); // #6136 — student-only now
        Assert.DoesNotContain(FeedGroupPolicy.DiscoverId, host);    // #6136 — student-only now
        Assert.Contains(FeedGroupPolicy.ActualId, host);
        Assert.Contains(FeedGroupPolicy.StudioId, host);
        Assert.Contains(FeedGroupPolicy.NotificationsId, host);
        Assert.Contains(FeedGroupPolicy.PractitionersId, host);
        Assert.DoesNotContain(FeedGroupPolicy.ScheduleId, host); // teacher-only, absent for host
    }

}
