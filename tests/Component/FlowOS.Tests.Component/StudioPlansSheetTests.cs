using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Components.Pages.Public;
using FlowOS.Web.Scheduling;
using Xunit;

namespace FlowOS.Tests.Component;

// #8390 — the «Абонементи» sheet over the phone front door (board SpacePlans). Each negative carries its control in the
// same test: an "absent" claim must fail for a sheet that simply rendered nothing.
public sealed class StudioPlansSheetTests : FlowOSTestContext
{
    private const string Slug = "demo-studio";

    private static MembershipPlanDto Plan(string name, int visits = 8, int validityDays = 60, long price = 160000, bool unlimited = false) =>
        new(Guid.NewGuid(), name, visits, unlimited, validityDays, price, IsActive: true);

    private static AvailableSlotDto Slot() =>
        new(Guid.NewGuid(), "Віньяса", DateTimeOffset.UtcNow.AddDays(1), DateTimeOffset.UtcNow.AddDays(1).AddHours(1), 12, 9, "Марія Бондар");

    private static StudioPublicHome Home(
        MembershipPlanDto[] plans, bool isBookingOpen = true, TrialClassPolicyResult? trial = null, AvailableSlotDto[]? slots = null) =>
        new("Demo Studio", Slug, null, "Київ", null, null, slots ?? [Slot()], [], plans, isBookingOpen, Trial: trial);

    private IRenderedComponent<StudioPlansSheet> Render(StudioPublicHome home) =>
        Render<StudioPlansSheet>(p => p.Add(c => c.Home, home).Add(c => c.Slug, Slug));

    [Fact]
    public void Row_ShowsNameTermsAndPrice_AndThePriceLeadsToThePurchase()
    {
        var plan = Plan("Ранковий", visits: 4, validityDays: 30, price: 70000);
        var cut = Render(Home([plan]));

        var row = Assert.Single(cut.FindAll(".spl-row"));
        Assert.Equal("Ранковий", row.QuerySelector(".spl-name")!.TextContent);
        Assert.Contains("4", row.QuerySelector(".spl-terms")!.TextContent);
        Assert.Contains("30", row.QuerySelector(".spl-terms")!.TextContent);
        Assert.Equal($"/s/{Slug}/buy/{plan.Id}", row.QuerySelector("a.spl-price")!.GetAttribute("href"));
        Assert.Contains("700", row.QuerySelector(".spl-price")!.TextContent);
    }

    // D19-M2 (#10466): the areas a plan covers are the small capitals line under its terms; a plan that covers none draws no line.
    [Fact]
    public void Row_SaysWhatThePlanCovers_AndDrawsNoLineWhenItCoversNothing()
    {
        var covering = Plan("Безліміт") with { Scope = PlanScope.Group | PlanScope.Online };
        var none = Plan("Порожній") with { Scope = PlanScope.None };
        var cut = Render(Home([covering, none]));

        var rows = cut.FindAll(".spl-row");
        Assert.Equal("group · online", rows[0].QuerySelector("[data-testid=plan-scope]")!.TextContent);
        Assert.Null(rows[1].QuerySelector("[data-testid=plan-scope]"));
    }

    [Fact]
    public void ManyPlans_AreManyRows_InTheOrderGiven()
    {
        var cut = Render(Home([Plan("Перший"), Plan("Безліміт", unlimited: true), Plan("Третій")]));

        Assert.Equal(["Перший", "Безліміт", "Третій"], cut.FindAll(".spl-name").Select(n => n.TextContent));
    }

    // The control for the test below: with booking open the price IS a link.
    [Fact]
    public void WhileBookingIsNotOpen_ThePriceIsALook_NotALink()
    {
        var open = Render(Home([Plan("А")]));
        Assert.Single(open.FindAll("a.spl-price"));

        var closed = Render(Home([Plan("А")], isBookingOpen: false));
        Assert.Empty(closed.FindAll("a.spl-price"));
        Assert.Contains("spl-price--inert", Assert.Single(closed.FindAll(".spl-price")).ClassList);
    }

    [Fact]
    public void Frame_IsTheLowerSheet_TitledByTheSection_AndClosesBackToThePage()
    {
        var cut = Render(Home([Plan("А")]));

        Assert.Contains("shs--short", cut.Find(".shs").ClassList);
        Assert.Equal("Memberships", cut.Find(".shs-title").TextContent);
        Assert.Equal($"/s/{Slug}", cut.Find("a.shs-scrim").GetAttribute("href"));
    }

    [Fact]
    public void Trial_IsOneRow_FreeOrAtItsPrice_OnlyWhenOfferedAndThereAreClasses()
    {
        var free = Render(Home([Plan("А")], trial: new TrialClassPolicyResult(true, TrialPricingMode.Free, null)));
        Assert.Equal("free", free.Find(".spl-trial-value").TextContent);

        var discounted = Render(Home([Plan("А")], trial: new TrialClassPolicyResult(true, TrialPricingMode.Discounted, 15000)));
        Assert.Contains("150", discounted.Find(".spl-trial-value").TextContent);

        Assert.Empty(Render(Home([Plan("А")], trial: new TrialClassPolicyResult(false, TrialPricingMode.Free, null))).FindAll(".spl-trial"));
        Assert.Empty(Render(Home([Plan("А")], trial: new TrialClassPolicyResult(true, TrialPricingMode.Free, null), slots: [])).FindAll(".spl-trial"));
    }
}
