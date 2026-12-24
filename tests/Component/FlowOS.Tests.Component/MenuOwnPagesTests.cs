using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Admin.Content;
using FlowOS.Web.Components.Pages.Admin.LearningPaths;
using FlowOS.Web.Components.Pages.Admin.Memberships;
using FlowOS.Web.Components.Pages.Practitioner.ContentHub;
using FlowOS.Web.Components.Pages.Practitioner.LearningPaths;
using FlowOS.Web.Components.Pages.Student;
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.Settings;
using Bunit.TestDoubles;
using Microsoft.AspNetCore.Components.Authorization;
using NSubstitute;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-N17 (#10622, layer 2, rows 3-5) — «Плани навчання» of a space and of a teacher and «Мої викладачі» are pages of their own: the page holds the body of the category, the way
// InstructorsPage does (Release.Menu.OwnPages removed, #10828 layer 7d).
public sealed class MenuOwnPagesTests : FlowOSTestContext
{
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
    [InlineData(SettingsDeepLinks.StudioAppsId, "/admin/apps")]
    [InlineData(SettingsTree.Rooms, "/practitioner/venues")]
    public void TheseIds_HaveAnOwnPage_AndNoOtherIdDoes(string id, string route)
    {
        Assert.Equal(route, SettingsDeepLinks.OwnPageFor(id));
        Assert.Equal(route, SettingsDeepLinks.OwnPageFor(id.ToUpperInvariant()));
        Assert.Null(SettingsDeepLinks.OwnPageFor(SettingsTree.SpaceProfile));
        Assert.Null(SettingsDeepLinks.OwnPageFor(null));
    }

    // #10946 — «Види абонементів» is the page `/admin/memberships/plans`, its settings category is gone.
    [Fact]
    public void TheKindsAddress_IsAPageWithTheBodyAndTheBackLinkOfTheSpace()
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
    public void TheTeachersLearningPaths_IsAPageWithTheBody_AndNoSettingsBackLink()
    {
        ComponentFactories.AddStub<LearningPathsSettingsBody>();

        var cut = Render<TeacherLearningPathsPage>();

        // Board LearningPlans has no «‹ Налаштування» head: the body draws its own (D52-J).
        Assert.NotNull(cut.FindComponent<Stub<LearningPathsSettingsBody>>());
        Assert.Empty(cut.FindAll("[data-testid=settings-back]"));
        Assert.DoesNotContain("/settings", PathAndQuery);
    }

    [Fact]
    public void MyTeachers_IsAPageWithTheBody_AndNoSettingsBackLink()
    {
        Services.AddSingleton<IReleaseFlagGate>(new OffReleaseFlagGate());
        ComponentFactories.AddStub<MyTeachersSettingsBody>();

        var cut = Render<MyTeachersPage>();

        Assert.NotNull(cut.FindComponent<Stub<MyTeachersSettingsBody>>());
        Assert.Empty(cut.FindAll("[data-testid=settings-back]"));
    }

    [Fact]
    public void MyTeachers_WithTheTeachersPageFlagOn_IsTheViewOfTheNewPage()
    {
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.RelationshipsTeachersPage));
        ComponentFactories.AddStub<MyTeachersSettingsBody>();
        ComponentFactories.AddStub<MyTeachersView>();

        var cut = Render<MyTeachersPage>();

        Assert.NotNull(cut.FindComponent<Stub<MyTeachersView>>());
        Assert.Empty(cut.FindComponents<Stub<MyTeachersSettingsBody>>());
    }

    [Fact]
    public void TheSpacesLearningPaths_IsNoLongerARedirect()
    {
        ComponentFactories.AddStub<LearningPathsSettingsBody>();
        var before = PathAndQuery;

        var cut = Render<LearningPathsPage>();

        cut.WaitForAssertion(() => Assert.NotNull(cut.FindComponent<Stub<LearningPathsSettingsBody>>()));
        Assert.Equal(before, PathAndQuery);
    }

    [Fact]
    public void TheSpacesPages_IsAPageWithTheMenuHead_AndTheBody()
    {
        ComponentFactories.AddStub<ContentPagesSettingsBody>();
        var before = PathAndQuery;

        var cut = Render<ContentHubPage>();

        cut.WaitForAssertion(() => Assert.NotNull(cut.FindComponent<Stub<ContentPagesSettingsBody>>()));
        Assert.Equal("/me/feed?menu=1", cut.Find("[data-testid=menu-back]").GetAttribute("href"));
        Assert.Equal(before, PathAndQuery);
    }

    // Board ContentPages: the eyebrow names the space whose pages these are (#13443).
    [Fact]
    public void TheSpacesPages_NamesTheSpaceAboveTheTitle()
    {
        ComponentFactories.AddStub<ContentPagesSettingsBody>();
        var tenant = Guid.NewGuid();
        Services.GetRequiredService<FlowOS.Web.Admin.IStudioSettingsClient>()
            .GetAsync(new TenantId(tenant), Arg.Any<CancellationToken>())
            .Returns(new FlowOS.Web.Admin.StudioSettingsDto("Простір Дихання", null, null, null, null, "UTC", IsGoogleSignInEnabled: false, IsFacebookSignInEnabled: false));
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim(FlowClaimTypes.TenantIdSnakeCase, tenant.ToString())], "test"));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<ContentHubPage>());

        cut.WaitForAssertion(() =>
        {
            var eyebrow = cut.Find(".mph-eyebrow");
            Assert.Equal("ПД", eyebrow.QuerySelector(".mph-initials")!.TextContent);
            Assert.Contains("Простір Дихання", eyebrow.TextContent);
        });
    }

    [Fact]
    public void TheTeachersPages_IsAPageWithTheMenuHead_AndTheOwnTitle()
    {
        ComponentFactories.AddStub<ContentPagesSettingsBody>();

        var cut = Render<PractitionerContentHubPage>();

        Assert.NotNull(cut.FindComponent<Stub<ContentPagesSettingsBody>>());
        Assert.Equal("My pages", cut.Find("h1.mph-title").TextContent);
    }
}
