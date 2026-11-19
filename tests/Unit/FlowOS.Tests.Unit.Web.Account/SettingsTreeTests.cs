using Xunit;
using FlowOS.Web.Components;
using FlowOS.Web.Settings;

namespace FlowOS.Tests.Unit.Web.Account;

public sealed class SettingsTreeTests
{
    private static SettingsTreeContext Student => new(AppFacet.Student);
    private static SettingsTreeContext Teacher(bool independent = false) => new(AppFacet.Teacher, independent);
    private static SettingsTreeContext Host => new(AppFacet.Host, HasSpace: true);

    [Fact]
    public void EveryId_IsGloballyUnique()
    {
        var ids = SettingsTree.Every.Select(n => n.Id).ToList();

        Assert.Equal(ids.Count, ids.Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void Student_SeesOnlyAccountAndStudentSections()
    {
        var sections = SettingsTree.VisibleFor(Student).Select(n => n.Section).Distinct().ToList();

        Assert.Equal([SettingsSection.Account, SettingsSection.Student], sections);
    }

    [Fact]
    public void Teacher_GetsTheTeacherSection_AndNotTheSpaceOne()
    {
        var visible = SettingsTree.VisibleFor(Teacher()).ToList();

        Assert.Contains(visible, n => n.Id == SettingsTree.TeachDisciplines);
        Assert.DoesNotContain(visible, n => n.Section == SettingsSection.Space);
    }

    [Fact]
    public void Teacher_PaymentsSubscriptionAndPublicFeed_NeedIndependence()
    {
        Assert.DoesNotContain(SettingsTree.VisibleFor(Teacher()), n => n.Id is SettingsTree.TeacherPayments or SettingsTree.TeacherSubscription or SettingsTree.PublicFeed);
        Assert.Contains(SettingsTree.VisibleFor(Teacher(independent: true)), n => n.Id == SettingsTree.TeacherPayments);
        Assert.Contains(SettingsTree.VisibleFor(Teacher(independent: true)), n => n.Id == SettingsTree.TeacherSubscription);
        Assert.Contains(SettingsTree.VisibleFor(Teacher(independent: true)), n => n.Id == SettingsTree.PublicFeed);
    }

    [Fact]
    public void Host_GetsTheSpaceSection_OnlyWithASpace()
    {
        Assert.Contains(SettingsTree.VisibleFor(Host), n => n.Id == SettingsTree.SpaceProfile);
        Assert.Contains(SettingsTree.VisibleFor(Host), n => n.Id == SettingsTree.SpacePeople);
        Assert.DoesNotContain(
            SettingsTree.VisibleFor(new SettingsTreeContext(AppFacet.Host, HasSpace: false)),
            n => n.Section == SettingsSection.Space);
    }

    // #8458 — nothing switches the facet any more, so a person who holds Teacher and Host sees both sections
    // whichever hat is on.
    [Theory]
    [InlineData(AppFacet.Student)]
    [InlineData(AppFacet.Teacher)]
    [InlineData(AppFacet.Host)]
    public void TeacherWhoAlsoHosts_SeesBothSections_WhicheverFacetIsActive(AppFacet facet)
    {
        var visible = SettingsTree.VisibleFor(new SettingsTreeContext(facet, HasSpace: true, HoldsTeacher: true, HoldsHost: true));

        Assert.Contains(visible, n => n.Section == SettingsSection.Teacher);
        Assert.Contains(visible, n => n.Id == SettingsTree.SpaceProfile);
    }

    [Fact]
    public void HeldHostRole_WithoutASpace_StillShowsNoSpaceSection()
    {
        var visible = SettingsTree.VisibleFor(new SettingsTreeContext(AppFacet.Teacher, HasSpace: false, HoldsTeacher: true, HoldsHost: true));

        Assert.DoesNotContain(visible, n => n.Section == SettingsSection.Space);
    }

    // A role the person does not hold contributes nothing, whatever the active facet says about the others.
    [Fact]
    public void HostWhoIsNotATeacher_NeverSeesTheTeacherSection()
    {
        var visible = SettingsTree.VisibleFor(new SettingsTreeContext(AppFacet.Host, HasSpace: true, HoldsHost: true));

        Assert.DoesNotContain(visible, n => n.Section == SettingsSection.Teacher);
    }

    // The ACTIVE facet alone (no held role reported) still contributes its own section: no other facet does.
    [Theory]
    [InlineData(AppFacet.Student)]
    [InlineData(AppFacet.Teacher)]
    [InlineData(AppFacet.Host)]
    public void OnlyTheActiveFacet_ContributesASection(AppFacet facet)
    {
        var visible = SettingsTree.VisibleFor(new SettingsTreeContext(facet, true, true));

        Assert.Equal(facet == AppFacet.Teacher, visible.Any(n => n.Section == SettingsSection.Teacher));
        Assert.Equal(facet == AppFacet.Host, visible.Any(n => n.Section == SettingsSection.Space));
    }

    [Theory]
    [InlineData(AppFacet.Student, SettingsTree.Disciplines)]
    [InlineData(AppFacet.Teacher, SettingsTree.TeachDisciplines)]
    [InlineData(AppFacet.Host, SettingsTree.SpaceDisciplines)]
    public void DisciplinesGate_OpensTheActiveFacetsOwnCategory(AppFacet facet, string expected)
    {
        var context = new SettingsTreeContext(facet, true, true);

        Assert.Equal(expected, SettingsTree.DisciplinesFor(facet));
        Assert.Contains(SettingsTree.VisibleFor(context), n => n.Id == expected);
    }

    // #7064 — the ids of the merged «Білінг» category (#6953) still resolve, to the payments half.
    [Fact]
    public void Resolve_MapsTheRetiredBillingIds_ToThePaymentsCategory()
    {
        Assert.Equal(SettingsTree.TeacherPayments, SettingsTree.Resolve("teacher-billing", Teacher(independent: true)));
        Assert.Equal(SettingsTree.SpacePayments, SettingsTree.Resolve("space-billing", Host));

        // Find is what picks the owning facet for a deep link, so it must see through the alias too.
        Assert.Equal(SettingsTree.TeacherPayments, SettingsTree.Find("teacher-billing")?.Id);
        Assert.Equal(SettingsTree.SpacePayments, SettingsTree.Find("space-billing")?.Id);
    }

    [Fact]
    public void Resolve_FallsBackToTheFirstVisibleCategory_ForAnUnknownOrInvisibleId()
    {
        var first = SettingsTree.VisibleFor(Student).First().Id;

        Assert.Equal(first, SettingsTree.Resolve(null, Student));
        Assert.Equal(first, SettingsTree.Resolve("no-such-category", Student));
        Assert.Equal(first, SettingsTree.Resolve(SettingsTree.SpaceProfile, Student));
        Assert.Equal(SettingsTree.Notifications, SettingsTree.Resolve("Notifications", Student));
    }

    // #6955 — «Абонементи» (the plan catalogue) is a Host-only category of the «Простір» section; no other facet,
    // and no Host without a space, ever sees it.
    [Fact]
    public void MembershipPlans_IsASpaceCategory_OnlyAHostWithASpaceSees()
    {
        var node = SettingsTree.Find(SettingsTree.MembershipPlans);

        Assert.NotNull(node);
        Assert.Equal(SettingsSection.Space, node.Section);
        Assert.Contains(SettingsTree.VisibleFor(Host), n => n.Id == SettingsTree.MembershipPlans);
        Assert.DoesNotContain(SettingsTree.VisibleFor(Teacher(independent: true)), n => n.Id == SettingsTree.MembershipPlans);
        Assert.DoesNotContain(SettingsTree.VisibleFor(Student), n => n.Id == SettingsTree.MembershipPlans);
        Assert.DoesNotContain(
            SettingsTree.VisibleFor(new SettingsTreeContext(AppFacet.Host, HasSpace: false)),
            n => n.Id == SettingsTree.MembershipPlans);
    }

    // #6957 — «Заняття» exists once per owner boundary: the teacher's (venue-less classes) and the space's (classes held in
    // the studio). Each is visible only to its own facet, and both share one label key.
    [Fact]
    public void Bookings_IsOneCategoryPerOwnerBoundary_EachVisibleOnlyToItsOwnFacet()
    {
        var teacher = SettingsTree.Find(SettingsTree.TeacherBookings);
        var space = SettingsTree.Find(SettingsTree.SpaceBookings);

        Assert.NotNull(teacher);
        Assert.NotNull(space);
        Assert.Equal(SettingsSection.Teacher, teacher.Section);
        Assert.Equal(SettingsSection.Space, space.Section);
        Assert.Equal(teacher.LabelKey, space.LabelKey);

        Assert.Contains(SettingsTree.VisibleFor(Host), n => n.Id == SettingsTree.SpaceBookings);
        Assert.DoesNotContain(SettingsTree.VisibleFor(Host), n => n.Id == SettingsTree.TeacherBookings);
        Assert.Contains(SettingsTree.VisibleFor(Teacher()), n => n.Id == SettingsTree.TeacherBookings);
        Assert.DoesNotContain(SettingsTree.VisibleFor(Teacher()), n => n.Id == SettingsTree.SpaceBookings);
        Assert.DoesNotContain(
            SettingsTree.VisibleFor(new SettingsTreeContext(AppFacet.Host, HasSpace: false)),
            n => n.Id == SettingsTree.SpaceBookings);
    }

    // #7062 — «Абонементи» sits directly after the space's «Заняття»: the ring and the master list both read the tree's order.
    [Fact]
    public void MembershipPlans_FollowsSpaceBookingsImmediately()
    {
        var ids = SettingsTree.VisibleFor(Host).Select(n => n.Id).ToList();

        Assert.Equal(ids.IndexOf(SettingsTree.SpaceBookings) + 1, ids.IndexOf(SettingsTree.MembershipPlans));
    }

    [Fact]
    public void MembershipPlansRoute_IsThePageOfTheKinds_NotACategory() =>
        Assert.Equal("/admin/memberships/plans", SettingsDeepLinks.MembershipPlansRoute);

    // #10946 — the category is gone: its old id leaves for the page whether or not Release.Menu.OwnPages is lit; the other N17 pages still wait for the flag.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheKindsCategory_AlwaysLeavesForItsPage(bool ownPagesLit) =>
        Assert.Equal("/admin/memberships/plans", SettingsDeepLinks.OwnPageFor(SettingsTree.MembershipPlans, ownPagesLit));

    [Fact]
    public void TheOtherOwnPages_NeedTheFlag()
    {
        Assert.Null(SettingsDeepLinks.OwnPageFor(SettingsTree.StudentPeople, ownPagesLit: false));
        Assert.Equal("/me/teachers", SettingsDeepLinks.OwnPageFor(SettingsTree.StudentPeople, ownPagesLit: true));
    }
}
