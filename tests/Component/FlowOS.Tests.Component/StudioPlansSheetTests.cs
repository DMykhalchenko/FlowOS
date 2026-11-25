using System.Globalization;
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
        var plan = Plan("Ранковий", visits: 4, validityDays: 30, price: 70000) with { Scope = PlanScope.Group | PlanScope.Online };
        var cut = Render(Home([plan]));

        var row = Assert.Single(cut.FindAll(".spl-row"));
        Assert.Equal("Ранковий", row.QuerySelector(".spl-name")!.TextContent);
        // D52-X37 — one line: what the plan covers, its validity, its visits (the component tests render the EN copy).
        Assert.Equal("group · online · 30 days · 4 classes", row.QuerySelector(".spl-terms")!.TextContent);
        Assert.Equal($"/s/{Slug}/buy/{plan.Id}", row.QuerySelector("a.spl-price")!.GetAttribute("href"));
        Assert.Contains("700", row.QuerySelector(".spl-price")!.TextContent);
    }

    // D19-M2 (#10466), D52-X37: the areas a plan covers are the FIRST part of its one terms line, not a second line; a plan that covers none
    // starts with its validity.
    [Fact]
    public void Row_SaysWhatThePlanCoversFirst_AndStartsWithTheValidityWhenItCoversNothing()
    {
        var covering = Plan("Безліміт", unlimited: true, validityDays: 30) with { Scope = PlanScope.Group | PlanScope.Online };
        var none = Plan("Порожній", visits: 8, validityDays: 60) with { Scope = PlanScope.None };
        var cut = Render(Home([covering, none]));

        var rows = cut.FindAll(".spl-row");
        Assert.Equal("group · online · 30 days · unlimited", rows[0].QuerySelector(".spl-terms")!.TextContent);
        Assert.Equal("60 days · 8 classes", rows[1].QuerySelector(".spl-terms")!.TextContent);
        Assert.Empty(cut.FindAll("[data-testid=plan-scope]"));
    }

    // D52-X37 — the visit count is ALWAYS shown and nothing is guessed from the name: a plan that names a count still carries its own,
    // and an unlimited plan says «без ліміту», never «0 занять». The Ukrainian forms follow 1 / 2–4 / 5+ and 11–14 (21 and 22 are 1 and 2 again).
    [Fact]
    public void InUkrainian_TheLineSaysTheCountInItsForm_AlwaysAndNeverFromTheName()
    {
        var previous = (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture);
        CultureInfo.CurrentCulture = CultureInfo.CurrentUICulture = new CultureInfo("uk");
        try
        {
            var plans = new[]
            {
                Plan("Абонемент на 8 занять", visits: 3, validityDays: 1),
                Plan("Безліміт · місяць", visits: 0, validityDays: 30, unlimited: true),
                Plan("Ранковий · 4 заняття", visits: 12, validityDays: 2),
                Plan("Два", visits: 21, validityDays: 21),
                Plan("Три", visits: 22, validityDays: 22),
                Plan("П'ять", visits: 5, validityDays: 5),
            };
            var cut = Render(Home(plans));

            Assert.Equal(
                [
                    "групові · 1 день · 3 заняття",
                    "групові · 30 днів · без ліміту",
                    "групові · 2 дні · 12 занять",
                    "групові · 21 день · 21 заняття",
                    "групові · 22 дні · 22 заняття",
                    "групові · 5 днів · 5 занять",
                ],
                cut.FindAll(".spl-terms").Select(t => t.TextContent));
            Assert.DoesNotContain("0 занять", cut.Markup, StringComparison.Ordinal);
        }
        finally
        {
            (CultureInfo.CurrentCulture, CultureInfo.CurrentUICulture) = previous;
        }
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
