using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.Web.Components.Pages.Admin.Content;
using FlowOS.Web.Components.Pages.Admin.LearningPaths;
using FlowOS.Web.Components.Pages.Admin.Memberships;
using FlowOS.Web.Components.Pages.Practitioner.ContentHub;
using FlowOS.Web.Components.Pages.Practitioner.LearningPaths;
using FlowOS.Web.Components.Pages.Student;
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.Settings;
using Bunit.TestDoubles;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-N17 (#10622, layer 2, rows 3-5) — «Плани навчання» of a space and of a teacher and «Мої викладачі» are pages of their own behind Release.Menu.OwnPages. Dark: every address leaves for the
// settings category it still is. Lit: the page holds the body of the category, the way InstructorsPage does.
public sealed class MenuOwnPagesTests : FlowOSTestContext
{
    private void FlagOn() =>
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.MenuOwnPages));

    private string PathAndQuery => new Uri(Services.GetRequiredService<NavigationManager>().Uri).PathAndQuery;

    private static void AssertRouted<TPage>(string route) where TPage : IComponent =>
        Assert.Contains(route, typeof(TPage).GetCustomAttributes(typeof(RouteAttribute), inherit: false).Cast<RouteAttribute>().Select(a => a.Template));

    [Theory]
    [InlineData(SettingsTree.SpaceLearningPaths, "/admin/learning-paths")]
    [InlineData(SettingsTree.LearningPaths, "/practitioner/learning-paths")]
    [InlineData(SettingsTree.StudentPeople, "/me/teachers")]
    [InlineData(SettingsTree.MembershipPlans, "/admin/memberships/plans")]
    [InlineData(SettingsTree.SpacePages, "/admin/content")]
    [InlineData(SettingsTree.Pages, "/practitioner/content")]
    public void TheSixIds_HaveAnOwnPage_AndNoOtherIdDoes(string id, string route)
    {
        Assert.Equal(route, SettingsDeepLinks.OwnPageFor(id));
        Assert.Equal(route, SettingsDeepLinks.OwnPageFor(id.ToUpperInvariant()));
        Assert.Null(SettingsDeepLinks.OwnPageFor(SettingsTree.SpaceProfile));
        Assert.Null(SettingsDeepLinks.OwnPageFor(null));
    }

    [Fact]
    public void FlagOff_TheTeachersLearningPathsAddress_LeavesForTheCategory()
    {
        AssertRouted<TeacherLearningPathsPage>("/practitioner/learning-paths");

        Render<TeacherLearningPathsPage>();

        Assert.Equal("/settings?active=learning-paths", PathAndQuery);
    }

    // #10946 — «Види абонементів» is the page `/admin/memberships/plans`, flag or no flag: its settings category is gone.
    [Fact]
    public void TheKindsAddress_IsAPageWithTheBodyAndTheBackLinkOfTheSpace_WithTheFlagDark()
    {
        AssertRouted<MembershipPlansListPage>("/admin/memberships/plans");
        ComponentFactories.AddStub<MembershipPlansSettingsBody>();

        var cut = Render<MembershipPlansListPage>();

        Assert.NotNull(cut.FindComponent<Stub<MembershipPlansSettingsBody>>());
        // #10985 — the head of the board MembershipPlans: «‹ МЕНЮ» (not «‹ Налаштування») and the title.
        Assert.Equal("/me/feed?menu=1", cut.Find("[data-testid=menu-back]").GetAttribute("href"));
        Assert.Empty(cut.FindAll("[data-testid=settings-back]"));
        Assert.Equal("Membership kinds", cut.Find("h1.mpp-title").TextContent);
        Assert.DoesNotContain("/settings", PathAndQuery);
    }

    [Fact]
    public void FlagOff_MyTeachers_LeavesForTheCategory_WithTheQueryItCarried()
    {
        AssertRouted<MyTeachersPage>("/me/teachers");
        var id = Guid.NewGuid();
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/me/teachers?teacher={id}");

        Render<MyTeachersPage>();

        Assert.Equal($"/settings?active=student-people&teacher={id}", PathAndQuery);
    }

    [Fact]
    public void FlagOn_TheTeachersLearningPaths_IsAPageWithTheBody_AndNoSettingsBackLink()
    {
        FlagOn();
        ComponentFactories.AddStub<LearningPathsSettingsBody>();

        var cut = Render<TeacherLearningPathsPage>();

        // Board LearningPlans has no «‹ Налаштування» head: the body draws its own (D52-J).
        Assert.NotNull(cut.FindComponent<Stub<LearningPathsSettingsBody>>());
        Assert.Empty(cut.FindAll("[data-testid=settings-back]"));
        Assert.DoesNotContain("/settings", PathAndQuery);
    }

    [Fact]
    public void FlagOn_MyTeachers_IsAPageWithTheBody_AndNoSettingsBackLink()
    {
        FlagOn();
        ComponentFactories.AddStub<MyTeachersSettingsBody>();

        var cut = Render<MyTeachersPage>();

        Assert.NotNull(cut.FindComponent<Stub<MyTeachersSettingsBody>>());
        Assert.Empty(cut.FindAll("[data-testid=settings-back]"));
    }

    [Fact]
    public void FlagOn_TheSpacesLearningPaths_IsNoLongerARedirect()
    {
        FlagOn();
        ComponentFactories.AddStub<LearningPathsSettingsBody>();
        var before = PathAndQuery;

        var cut = Render<LearningPathsPage>();

        cut.WaitForAssertion(() => Assert.NotNull(cut.FindComponent<Stub<LearningPathsSettingsBody>>()));
        Assert.Equal(before, PathAndQuery);
    }

    [Fact]
    public void FlagOff_ThePagesAddresses_LeaveForTheirCategories()
    {
        AssertRouted<ContentHubPage>("/admin/content");
        Render<ContentHubPage>();
        Assert.Equal("/settings?active=space-pages", PathAndQuery);

        AssertRouted<PractitionerContentHubPage>("/practitioner/content");
        Render<PractitionerContentHubPage>();
        Assert.Equal("/settings?active=pages", PathAndQuery);
    }

    [Fact]
    public void FlagOn_TheSpacesPages_IsAPageWithTheMenuHead_AndTheBody()
    {
        FlagOn();
        ComponentFactories.AddStub<ContentPagesSettingsBody>();
        var before = PathAndQuery;

        var cut = Render<ContentHubPage>();

        cut.WaitForAssertion(() => Assert.NotNull(cut.FindComponent<Stub<ContentPagesSettingsBody>>()));
        Assert.Equal("/me/feed?menu=1", cut.Find("[data-testid=menu-back]").GetAttribute("href"));
        Assert.Equal(before, PathAndQuery);
    }

    [Fact]
    public void FlagOn_TheTeachersPages_IsAPageWithTheMenuHead_AndTheOwnTitle()
    {
        FlagOn();
        ComponentFactories.AddStub<ContentPagesSettingsBody>();

        var cut = Render<PractitionerContentHubPage>();

        Assert.NotNull(cut.FindComponent<Stub<ContentPagesSettingsBody>>());
        Assert.Equal("My pages", cut.Find("h1.mph-title").TextContent);
    }
}
