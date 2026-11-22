using Bunit;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.Memberships;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace FlowOS.Tests.Component;

// #6955 — «Простір → Абонементи»: the studio's sellable MembershipPlan catalogue, moved out of the «Види» sub-view of
// the «Абонементи» feed cell. A catalogue category lists and links; the plan FORMS keep their own routes. #10946 (board MembershipPlans): «+ Новий вид ›» is the FIRST row, under the header (D52-X6), a row says «N активних», a line says a kind is a template.
public sealed class MembershipPlansSettingsBodyTests : FlowOSTestContext
{
    private readonly TenantId _tenant = TenantId.New();
    private readonly IMembershipAdminClient _client = Substitute.For<IMembershipAdminClient>();

    public MembershipPlansSettingsBodyTests() => Services.AddSingleton(_client);

    private static MembershipPlanDto Plan(string name, bool isActive = true) =>
        new(Guid.NewGuid(), name, 8, false, 30, 120000, isActive);

    private void Returns(params MembershipPlanDto[] plans) =>
        _client.GetPlansAsync(_tenant, false, Arg.Any<CancellationToken>()).Returns(plans);

    private IRenderedComponent<MembershipPlansSettingsBody> RenderBody() =>
        Render<MembershipPlansSettingsBody>(p => p.Add(c => c.Tenant, _tenant));

    [Fact]
    public void AddRow_LinksToTheNewPlanForm_EvenWhenTheCatalogueIsEmpty()
    {
        Returns();

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".mp-empty")));
        Assert.Equal("/admin/memberships/plans/new", Assert.Single(cut.FindAll("a.mp-new")).GetAttribute("href"));
    }

    [Fact]
    public void EachPlan_IsADrillInRow_ToItsOwnEditForm()
    {
        var plan = Plan("8 visits a month");
        Returns(plan);

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Contains("8 visits a month", cut.Markup));
        var hrefs = cut.FindAll("a.mp-row").Select(a => a.GetAttribute("href")).ToList();
        Assert.Contains($"/admin/memberships/plans/{plan.Id}/edit", hrefs);
    }

    // The board's row: the term, the pause rule and the areas the kind covers, the price, and «N активних» from the memberships issued or bought from THIS kind.
    [Fact]
    public void ARow_SaysTermPauseAreas_AndHowManyMembershipsOfThatKindAreActive()
    {
        var held = new MembershipPlanDto(Guid.NewGuid(), "8 visits", 8, false, 60, 160000, true, PauseDaysAllowed: 14);
        var nobody = new MembershipPlanDto(Guid.NewGuid(), "Unlimited", 0, true, 30, 280000, true);
        Returns(held, nobody);
        _client.GetActiveCountsByPlanAsync(_tenant, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(new Dictionary<Guid, int> { [held.Id] = 12 });

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("a.mp-row").Count));
        var rows = cut.FindAll("a.mp-row");
        Assert.Contains("60 days · pause up to 14 days", rows[0].TextContent);
        Assert.Contains("12 active", rows[0].TextContent);
        Assert.Contains("30 days · no pause", rows[1].TextContent);
        Assert.Contains("0 active", rows[1].TextContent);
    }

    [Fact]
    public void TheNewKindRowIsTheFirstOne_UnderTheHeader_AndNothingActionableEndsTheList()
    {
        Returns(Plan("8 visits a month"));

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("a.mp-row")));
        var children = cut.Find(".membership-plans-settings-body").Children.Select(c => c.ClassList.FirstOrDefault()).ToList();
        Assert.Equal(["mp-new", "mp-list", "mp-note"], children);
        Assert.Equal("New kind", cut.Find("a.mp-new").TextContent.Trim());
        Assert.NotNull(cut.Find("a.mp-new .mp-new-ring svg"));
        Assert.Empty(cut.FindAll("a.mp-add"));
        Assert.Contains("template", cut.Find(".mp-note").TextContent);
    }

    // The count is an extra: a failed read keeps the catalogue.
    [Fact]
    public void AFailedCountRead_KeepsTheCatalogue()
    {
        Returns(Plan("8 visits a month"));
        _client.GetActiveCountsByPlanAsync(_tenant, Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Throws(new InvalidOperationException("boom"));

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Contains("8 visits a month", cut.Markup));
        Assert.Contains("0 active", cut.Find("a.mp-row").TextContent);
    }

    [Fact]
    public void WithdrawnPlans_ListAfterTheActiveOnes_AndSayWhyTheyAreThere()
    {
        Returns(Plan("A withdrawn one", isActive: false), Plan("Z active one"));

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("[role=listitem]").Count));
        var rows = cut.FindAll("[role=listitem]");
        Assert.Contains("Z active one", rows[0].TextContent);
        Assert.Contains("A withdrawn one", rows[1].TextContent);
        Assert.Contains("Withdrawn", rows[1].TextContent);
        Assert.DoesNotContain("Withdrawn", rows[0].TextContent);
    }

    // The same plan reads «1200 ₴» on /s/{slug}; the place the operator priced it must not spell the number twice.
    [Fact]
    public void Price_IsWrittenTheWayTheStorefrontWritesIt()
    {
        Returns(Plan("8 visits a month"));

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Contains("8 visits a month", cut.Markup));
        var row = cut.Find("[role=listitem]").TextContent;
        Assert.Contains("1\u00A0200\u00A0₴", row, StringComparison.Ordinal);
        Assert.DoesNotContain("UAH", row, StringComparison.Ordinal);
    }

    [Fact]
    public void ALoadFailure_ShowsARetry_AndRetryReloads()
    {
        _client.GetPlansAsync(_tenant, false, Arg.Any<CancellationToken>())
            .Throws(new InvalidOperationException("boom"));
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fer")));

        Returns(Plan("Recovered plan"));
        cut.Find(".fer-retry").Click();

        cut.WaitForAssertion(() => Assert.Contains("Recovered plan", cut.Markup));
        Assert.Empty(cut.FindAll(".fer"));
    }

    [Fact]
    public void WithNoTenant_NothingIsQueried()
    {
        var cut = Render<MembershipPlansSettingsBody>();

        Assert.Empty(cut.FindAll("[role=listitem]"));
        _client.DidNotReceiveWithAnyArgs().GetPlansAsync(default, default, default);
    }
}
