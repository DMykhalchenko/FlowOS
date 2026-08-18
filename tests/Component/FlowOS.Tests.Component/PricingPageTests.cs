using FlowOS.Web.Components.Pages.Public;
using FlowOS.Web.Pricing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace FlowOS.Tests.Component;

// #4151 — canon: docs/ui/pages/pricing/spec.md. The page has two honest shapes, and which one it takes
// is decided by configuration the owner has not ratified yet (open-core-boundary-blueprint.md §7.2). The
// case worth guarding is the ABSENT one: with no catalogue the page must still say what free includes
// and must NOT invent a number, because the acquirer review compares this page against the actual charge.
public sealed class PricingPageTests : FlowOSTestContext
{
    [Fact]
    public void WithNoCatalogue_ShowsTheTiersAndTheNoPriceNotice_ButNoAmount()
    {
        WireUp(new PricingCatalogueOptions());

        var cut = Render<PricingPage>();

        Assert.Equal(2, cut.FindAll(".pr-tier").Count);
        Assert.Empty(cut.FindAll(".pr-amount"));
        Assert.Single(cut.FindAll(".pr-soon"));

        // The free tier's capability list is canon copy, not configuration — it renders whether or not
        // anyone has decided what Pro costs.
        Assert.Equal(5, cut.FindAll(".pr-tier:first-child .pr-cap").Count);
    }

    [Fact]
    public void WithAProPrice_ShowsTheAmountAndDropsTheNotice()
    {
        WireUp(new PricingCatalogueOptions
        {
            Plans =
            [
                new PricingPlanOption { Key = "free", Amount = 0m, Currency = "UAH", Period = "month" },
                new PricingPlanOption { Key = "pro", Amount = 490m, Currency = "UAH", Period = "month" }
            ]
        });

        var cut = Render<PricingPage>();

        Assert.Equal(2, cut.FindAll(".pr-amount").Count);
        Assert.Contains("490", cut.Markup);
        Assert.Contains("₴", cut.Markup);
        Assert.Empty(cut.FindAll(".pr-soon"));
    }

    // #4166 — the shape this issue adds: more than one priced period for the same "pro" key renders as
    // a stacked list instead of duplicating the card, and the capability list stays singular.
    [Fact]
    public void WithMultiplePricedPeriods_RendersAStackedListNotAPriceLine()
    {
        WireUp(new PricingCatalogueOptions
        {
            Plans =
            [
                new PricingPlanOption { Key = "free", Amount = 0m, Currency = "UAH", Period = "month" },
                new PricingPlanOption { Key = "pro", Amount = 500m, Currency = "UAH", Period = "month" },
                new PricingPlanOption { Key = "pro", Amount = 2500m, Currency = "UAH", Period = "sixMonth" },
                new PricingPlanOption { Key = "pro", Amount = 5000m, Currency = "UAH", Period = "year" }
            ]
        });

        var cut = Render<PricingPage>();

        // Free tier keeps its single .pr-price line; Pro's three periods render as one stacked list.
        Assert.Single(cut.FindAll(".pr-tier:first-child .pr-price"));
        Assert.Empty(cut.FindAll(".pr-tier-pro .pr-price"));
        Assert.Single(cut.FindAll(".pr-price-list"));
        Assert.Equal(3, cut.FindAll(".pr-price-option").Count);
        Assert.Contains("500", cut.Markup);
        Assert.Contains("2", cut.Markup);
        Assert.Contains("5", cut.Markup);
        Assert.Empty(cut.FindAll(".pr-soon"));

        // The capability list is not duplicated per period — still exactly the two gated capabilities.
        Assert.Equal(2, cut.FindAll(".pr-tier-pro .pr-cap").Count);
    }

    // A configured merchant is the half an acquirer actually reads. Each row is rendered only when it
    // has a value, so the assertion is on the COUNT as well as the content: a page that rendered every
    // row with an empty value would still contain the legal name and would still pass a contains-check.
    [Fact]
    public void WithMerchantRequisites_RendersOnlyTheRowsThatHaveValues()
    {
        WireUp(new PricingCatalogueOptions
        {
            Merchant = new PricingMerchantOptions
            {
                LegalName = "ФОП Тестовий Т. Т.",
                RegistrationId = "1234567890",
                Email = "billing@flowos.in.ua"
            }
        });

        var cut = Render<PricingPage>();

        Assert.Contains("ФОП Тестовий Т. Т.", cut.Markup);
        Assert.Contains("1234567890", cut.Markup);
        Assert.Contains("billing@flowos.in.ua", cut.Markup);

        // what-is-sold, seller, registration, currency, delivery, refunds, payment, contacts.
        // Address, tax note and support hours were not configured and must be absent entirely.
        Assert.Equal(8, cut.FindAll(".pr-row").Count);
        Assert.DoesNotContain(cut.FindAll(".pr-val"), v => string.IsNullOrWhiteSpace(v.TextContent));
    }

    [Fact]
    public void WithNoMerchantAtAll_StillDisclosesWhatIsSoldAndHowPaymentWorks()
    {
        WireUp(new PricingCatalogueOptions());

        var cut = Render<PricingPage>();

        // what-is-sold, currency, delivery, refunds, payment — the five that are copy, not config.
        Assert.Equal(5, cut.FindAll(".pr-row").Count);
        Assert.Contains("3-D Secure", cut.Markup);
        Assert.Single(cut.FindAll("a[href='/offer']"));
        Assert.Single(cut.FindAll("a[href='/refund-policy']"));
        Assert.Single(cut.FindAll("a[href='/privacy']"));
    }

    // AC #4 of #4151: every public page offers a locale switch. It is LandingLayout's banner that
    // provides it (#3612), so what this page owes is to add no second one of its own.
    [Fact]
    public void DoesNotRenderItsOwnLanguageSwitcher()
    {
        WireUp(new PricingCatalogueOptions());

        var cut = Render<PricingPage>();

        Assert.Empty(cut.FindAll("form[action='/culture/set']"));
    }

    // The defect this pins was live in the first cut of this page: it advertised the open-core
    // blueprint's long-term automation axis (cross-room scheduling, bookkeeping, analytics,
    // white-label, integrations at scale) as though it were purchasable. `pro/` holds a LICENSE and a
    // README; `IProEntitlementQuery` gates Shop (#3181) and Achievements (#3182) and nothing else. A
    // capability named beside an amount is a claim the product must answer for — and this page exists
    // partly to be read by an acquirer, who checks exactly that.
    [Fact]
    public void TheProTier_ListsOnlyWhatIsActuallyGated()
    {
        WireUp(new PricingCatalogueOptions());

        var cut = Render<PricingPage>();

        Assert.Equal(2, cut.FindAll(".pr-tier-pro .pr-cap").Count);
        Assert.Contains("Shop", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("Achievements", cut.Markup, StringComparison.Ordinal);

        // The positive half above makes this negative half mean something: the list rendered, and
        // these are absent from it rather than the whole tier having failed to render.
        Assert.DoesNotContain("White-label", cut.Markup, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("bookkeeping", cut.Markup, StringComparison.OrdinalIgnoreCase);
    }

    // #4151 review finding: the disclosure block asserts, as a fact an acquirer checks, that the card is
    // charged in hryvnia. A plan priced in anything else would render an amount directly above a sentence
    // contradicting it, so the catalogue refuses the configuration rather than the page hiding the clash.
    [Fact]
    public void ANonUahCurrency_IsRejectedByValidation()
    {
        var options = new PricingCatalogueOptions
        {
            Plans = [new PricingPlanOption { Key = "pro", Amount = 49m, Currency = "EUR", Period = "month" }]
        };

        var failures = options.Validate().ToArray();

        Assert.Contains(failures, f => f.Contains("EUR", StringComparison.Ordinal));

        // The positive half, in the same test: the identical catalogue in UAH passes, so the rejection
        // above is about the currency and not about some other rule failing first.
        options.Plans[0].Currency = "UAH";
        Assert.Empty(options.Validate());
    }

    [Theory]
    [InlineData("enterprise", "month")]
    [InlineData("pro", "fortnight")]
    public void AnUnknownKeyOrPeriod_IsRejected(string key, string period)
    {
        var options = new PricingCatalogueOptions
        {
            Plans = [new PricingPlanOption { Key = key, Amount = 1m, Currency = "UAH", Period = period }]
        };

        Assert.NotEmpty(options.Validate());
    }

    // #4166 — sixMonth joins month/year as a known period, and a second "pro" entry for a different
    // period is a second price point on the same tier, not a duplicate-key error.
    [Fact]
    public void ASixMonthPeriod_IsAccepted()
    {
        var options = new PricingCatalogueOptions
        {
            Plans =
            [
                new PricingPlanOption { Key = "pro", Amount = 500m, Currency = "UAH", Period = "month" },
                new PricingPlanOption { Key = "pro", Amount = 2500m, Currency = "UAH", Period = "sixMonth" }
            ]
        };

        Assert.Empty(options.Validate());
    }

    // A malformed entry among several for the same key must still fail startup, per period.
    [Fact]
    public void AMalformedEntryAmongMultiplePeriods_StillFailsValidation()
    {
        var options = new PricingCatalogueOptions
        {
            Plans =
            [
                new PricingPlanOption { Key = "pro", Amount = 500m, Currency = "UAH", Period = "month" },
                new PricingPlanOption { Key = "pro", Amount = -1m, Currency = "UAH", Period = "sixMonth" }
            ]
        };

        Assert.Contains(options.Validate(), f => f.Contains("Amount", StringComparison.Ordinal));
    }

    [Fact]
    public void FindPlans_OrdersByPeriod_MonthThenSixMonthThenYear()
    {
        var options = new PricingCatalogueOptions
        {
            Plans =
            [
                new PricingPlanOption { Key = "pro", Amount = 5000m, Currency = "UAH", Period = "year" },
                new PricingPlanOption { Key = "pro", Amount = 500m, Currency = "UAH", Period = "month" },
                new PricingPlanOption { Key = "pro", Amount = 2500m, Currency = "UAH", Period = "sixMonth" }
            ]
        };

        var plans = options.FindPlans("pro");

        Assert.Equal(["month", "sixMonth", "year"], plans.Select(p => p.Period));
    }

    [Fact]
    public void TheShippedDefaultConfiguration_IsValid()
    {
        // The empty catalogue that appsettings.json ships is a supported state, not a misconfiguration —
        // ValidateOnStart must not refuse to boot a deployment nobody has priced yet.
        Assert.Empty(new PricingCatalogueOptions().Validate());
    }

    private void WireUp(PricingCatalogueOptions options) =>
        Services.AddSingleton<IOptions<PricingCatalogueOptions>>(Options.Create(options));
}
