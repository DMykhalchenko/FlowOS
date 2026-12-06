using System.Globalization;
using FlowOS.Modules.Platform.Domain.Subscriptions;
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

        Assert.Equal(3, cut.FindAll(".pr-tier").Count);
        Assert.Empty(cut.FindAll(".pr-amount"));
        Assert.Single(cut.FindAll(".pr-soon"));

        // The two free columns' capability lists are canon copy (the boards'), not configuration — they render
        // whether or not anyone has decided what a paid tier costs.
        Assert.Equal(4, cut.FindAll(".pr-tier:nth-child(1) .pr-cap").Count);
        Assert.Equal(4, cut.FindAll(".pr-tier:nth-child(2) .pr-cap").Count);
    }

    [Fact]
    public void WithAPaidPrice_ShowsTheAmountAndDropsTheNotice()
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

        // Only the Pro column carries an amount; the two free columns say «безкоштовно» in words, so the
        // catalogue's configured 0 ₴ for the free tier is not drawn as a price.
        var amount = Assert.Single(cut.FindAll(".pr-amount"));
        Assert.Contains("490", amount.TextContent);
        Assert.Contains("₴", amount.TextContent);
        Assert.Equal(2, cut.FindAll(".pr-tier-free").Count);
        Assert.Empty(cut.FindAll(".pr-soon"));
    }

    // #4402 — the notice asks "is any PAID tier announced?", so the free tier's configured 0 ₴ must not
    // answer it. Without this the page would drop the «ціни оголосимо» notice the moment anyone wrote
    // a free-tier row into the catalogue, silently, while no paid price existed anywhere.
    [Fact]
    public void WithOnlyTheFreeTierPriced_StillShowsTheNoPriceNotice()
    {
        WireUp(new PricingCatalogueOptions
        {
            Plans = [new PricingPlanOption { Key = "free", Amount = 0m, Currency = "UAH", Period = "month" }]
        });

        var cut = Render<PricingPage>();

        Assert.Single(cut.FindAll(".pr-soon"));

        // The positive half: the free columns DID render («безкоштовно» in words, no configured 0 ₴), so the notice
        // above is about the paid tier and not about the catalogue having failed to bind at all.
        Assert.Equal(2, cut.FindAll(".pr-tier-free").Count);
        Assert.Empty(cut.FindAll(".pr-amount"));
    }

    // Pro names what it builds on as its first row («Усе з «Без Pro»»), instead of re-listing the free rows.
    // «Без Pro» builds on nothing and carries no such row.
    [Fact]
    public void TheProTier_NamesWhatItBuildsOn_AsItsFirstRow_AndFreeDoesNot()
    {
        WireUp(new PricingCatalogueOptions());

        var cut = Render<PricingPage>();

        var freeName = cut.Find(".pr-tier:nth-child(2) .pr-tier-name").TextContent;
        Assert.Contains(freeName, cut.FindAll(".pr-tier-pro .pr-cap")[0].TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain(cut.FindAll(".pr-tier:nth-child(2) .pr-cap"), row => row.TextContent.Contains(freeName, StringComparison.Ordinal));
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

        // The free columns carry no price line (words, not an amount); Pro's three periods render as one stacked list.
        Assert.Empty(cut.FindAll(".pr-tier:not(.pr-tier-pro) .pr-price"));
        Assert.Empty(cut.FindAll(".pr-tier-pro .pr-price"));
        Assert.Single(cut.FindAll(".pr-price-list"));
        Assert.Equal(3, cut.FindAll(".pr-price-option").Count);
        Assert.Contains("500", cut.Markup);
        Assert.Contains("2", cut.Markup);
        Assert.Contains("5", cut.Markup);
        Assert.Empty(cut.FindAll(".pr-soon"));

        // The capability list is not duplicated per period — still exactly the gated-and-usable
        // capabilities (#4894: Shop is gated but not listed, pending #4765 + fiscalization).
        Assert.Equal(3, cut.FindAll(".pr-tier-pro .pr-cap").Count);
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
    // README; `IProEntitlementQuery` gates the online payment-provider connect (#4337), online-class
    // creation (#6978), Shop (#3181) and Achievements (#3182, unlisted since #6960) and nothing else. A capability named beside an amount is a claim the
    // product must answer for — and this page exists partly to be read by an acquirer, who checks
    // exactly that.
    [Fact]
    public void TheProTier_ListsOnlyWhatIsActuallyGated()
    {
        WireUp(new PricingCatalogueOptions());

        var cut = Render<PricingPage>();

        Assert.Equal(3, cut.FindAll(".pr-tier-pro .pr-cap").Count);
        var pro = cut.Find(".pr-tier-pro").TextContent;
        Assert.Contains("Online payment", pro, StringComparison.Ordinal);
        Assert.Contains("monobank", pro, StringComparison.Ordinal);
        Assert.Contains("LiqPay", pro, StringComparison.Ordinal);

        // #6960 — Achievements left the Pro promise, and the page must not promise what #6978/DEC-171
        // excludes: recordings, 1:1 booking by availability (#5443), hybrid, automatic rooms.
        Assert.DoesNotContain("Achievements", cut.Find(".pr-tier-pro").TextContent, StringComparison.Ordinal);
        Assert.DoesNotContain("recording", cut.Find(".pr-tier-pro").TextContent, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("hybrid", cut.Find(".pr-tier-pro").TextContent, StringComparison.OrdinalIgnoreCase);

        // Pro sells the ONLINE rail only. PaymentProviderRail.IsOnline is false for PrivatBankTerminal
        // — paying at the studio stays free (owner ruling on the #4337 PR) — so the terminal must never be
        // named beside Pro's price: that would sell a capability that is not gated, which is the same
        // defect as selling one that is not built. The boards' free column says «payment on the spot»
        // without naming a terminal (Cap6's wording is not on them; DEC-309 C4 is raised with the owner).
        Assert.DoesNotContain("PrivatBank", pro, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("on the spot", cut.Find(".pr-tier:nth-child(2)").TextContent, StringComparison.OrdinalIgnoreCase);

        // Shop gates correctly (ShopAdminClient, #3181) but is deliberately absent here (#4894): no
        // tenant can act on the entitlement today — no public storefront (#4765) and a card checkout is
        // refused without a wired fiscalization path (docs/domain/shop.md:89). A capability that is
        // gated but not usable is the same defect as one that is not built.
        Assert.DoesNotContain("Shop", cut.Markup, StringComparison.Ordinal);

        // The positive half above makes this negative half mean something: the lists rendered, and
        // these are absent from them rather than the tiers having failed to render.
        Assert.DoesNotContain("White-label", cut.Markup, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("bookkeeping", cut.Markup, StringComparison.OrdinalIgnoreCase);
    }

    // #7567 — two lines that are not on the boards stay below the cards because the acquirer reads this page: the platform-billing
    // scope, and the bounded promise that some capability ships as a separate module outside Pro's price (#5032). They are
    // not inside any card, so the cards' rows still carry only what the boards draw.
    [Fact]
    public void TheAcquirersTwoLines_StayBelowTheCards_AndOutsideThem()
    {
        WireUp(new PricingCatalogueOptions());

        var cut = Render<PricingPage>();

        var lines = cut.FindAll(".pr-scope").Select(l => l.TextContent).ToList();
        Assert.Equal(2, lines.Count);
        Assert.Contains(lines, l => l.Contains("separate modules", StringComparison.Ordinal));
        Assert.Empty(cut.FindAll(".pr-tier .pr-scope"));
    }

    // Owner 2026-10-26 — the page is anonymous, so «Активувати Pro» leads to the sign-in door, not to /bring-flowos (that is the
    // request «bring FlowOS to my space», DEC-312, and says nothing about Pro). Pro's is the one solid key; the other two are outlined.
    [Fact]
    public void TheProKey_LeadsToSignIn_NotToBringFlowOS_AndIsTheOnlySolidKey()
    {
        WireUp(new PricingCatalogueOptions());

        var cut = Render<PricingPage>();

        var pro = cut.Find(".pr-tier-pro .pr-cta a");
        Assert.Equal("/account/sign-in", pro.GetAttribute("href"));
        Assert.Contains("lp-btn-fill", pro.ClassList);
        Assert.DoesNotContain(cut.FindAll(".pr-cta a"), a => a.GetAttribute("href")!.Contains("bring-flowos", StringComparison.Ordinal));
        Assert.Equal(2, cut.FindAll(".pr-cta a.lp-btn-glass").Count);
    }

    // DEC-309 C5 — the weekly limits are ratified but not built, and the page may not state a limit the product does not
    // enforce: it says «with a limit» and sends the reader to the catalogue, and no capability row carries a number.
    [Fact]
    public void NoLimitIsWrittenByNumber_AndTheCatalogueIsNamedAsTheirSource()
    {
        WireUp(new PricingCatalogueOptions());

        var cut = Render<PricingPage>();

        var rows = cut.FindAll(".pr-cap").Select(r => r.TextContent).ToList();
        Assert.NotEmpty(rows);
        Assert.DoesNotContain(rows, row => row.Any(char.IsDigit));
        Assert.Contains(rows, row => row.Contains("with a limit", StringComparison.OrdinalIgnoreCase));
        Assert.Contains("tariff catalogue", cut.Find(".pr-tier-pro .pr-tier-footnote").TextContent, StringComparison.OrdinalIgnoreCase);
    }

    // #4402 — DEC-088's Старт/Бізнес are not tiers of this product: 500/2500/5000 are ONE tier's
    // periods (owner 2026-08-26). The catalogue refuses those keys rather than the page silently
    // dropping a configured price nobody can see. The code never behaved otherwise — every gate calls
    // the plan-agnostic GrantsPro, and IsAtLeastAsync (#4476) has zero call sites.
    [Theory]
    [InlineData("starter")]
    [InlineData("business")]
    public void ATierKeyFromTheSupersededLadder_IsRefusedByValidation(string key)
    {
        var options = new PricingCatalogueOptions
        {
            Plans = [new PricingPlanOption { Key = key, Amount = MonthlyPrice, Currency = "UAH", Period = "month" }]
        };

        Assert.Contains(options.Validate(), f => f.Contains(key, StringComparison.OrdinalIgnoreCase));

        // The control: the identical catalogue on a key the page DOES render passes, so the rejection
        // is about that key and not about every plan failing some other rule first.
        options.Plans[0].Key = "pro";
        Assert.Empty(options.Validate());
    }

    // #4151 review finding: the disclosure block asserts, as a fact an acquirer checks, that the card is
    // charged in hryvnia. A plan priced in anything else would render an amount directly above a sentence
    // contradicting it, so the catalogue refuses the configuration rather than the page hiding the clash.
    [Fact]
    public void ANonUahCurrency_IsRejectedByValidation()
    {
        var options = new PricingCatalogueOptions
        {
            // The amount is the charged one so that the control below isolates the CURRENCY: flipping to
            // UAH must leave a catalogue that passes every other rule, the #4556 agreement one included.
            Plans = [new PricingPlanOption { Key = "pro", Amount = MonthlyPrice, Currency = "EUR", Period = "month" }]
        };

        var failures = options.Validate().ToArray();

        Assert.Contains(failures, f => f.Contains("EUR", StringComparison.Ordinal));

        // #4556 — and it must be the ONLY failure. The agreement rule is gated on the currency, because
        // «re-price the domain table» is wrong advice for an entry whose actual fault is that it is
        // priced in euro.
        Assert.Single(failures);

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
                new PricingPlanOption { Key = "pro", Amount = MonthlyPrice, Currency = "UAH", Period = "month" },
                new PricingPlanOption { Key = "pro", Amount = PriceFor(BillingPeriod.SixMonth), Currency = "UAH", Period = "sixMonth" }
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
                new PricingPlanOption { Key = "pro", Amount = PriceFor(BillingPeriod.SixMonth), Currency = "UAH", Period = "sixMonth" }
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

    // #4556 — the missing invariant. The catalogue and SubscriptionPlanPricing were two independently
    // edited copies of the same number with no code path between them, and they drifted silently once
    // already (six months moved 2500 -> 2700 in #4402/#4531; this file's own test still carried 2500 until
    // this change). #4554 turned that from a marketing mismatch into a contract one: the public offer
    // defers to /pricing for «the price in effect at the moment of charge».
    [Theory]
    [InlineData("month")]
    [InlineData("sixMonth")]
    [InlineData("year")]
    public void AProAmountThatDisagreesWithTheChargedPrice_IsRefused(string period)
    {
        var charged = PriceFor(period switch
        {
            "month" => BillingPeriod.Month,
            "sixMonth" => BillingPeriod.SixMonth,
            _ => BillingPeriod.Year,
        });

        var options = new PricingCatalogueOptions
        {
            Plans = [new PricingPlanOption { Key = "pro", Amount = charged + 1m, Currency = "UAH", Period = period }]
        };

        Assert.Contains(options.Validate(), f => f.Contains("SubscriptionPlanPricing", StringComparison.Ordinal));

        // The control, in the same test: the identical catalogue at the charged price passes, so the
        // refusal is about the amount disagreeing and not about some other rule failing first.
        options.Plans[0].Amount = charged;
        Assert.Empty(options.Validate());
    }

    // Omitting the price is still legal — that is the honest no-price state, and the rule above must not
    // have turned an unpriced catalogue into a startup failure.
    [Fact]
    public void AProEntryWithNoAmount_IsStillAccepted()
    {
        var options = new PricingCatalogueOptions
        {
            Plans = [new PricingPlanOption { Key = "pro", Amount = null, Currency = "UAH", Period = "month" }]
        };

        Assert.Empty(options.Validate());
    }

    // The free tier is not in the domain table — its 0 is a fact about the kernel, not a price the
    // checkout charges — so the agreement rule must not reach it and refuse the one figure that is right.
    [Fact]
    public void TheFreeTierZero_IsNotComparedAgainstTheChargedPrice()
    {
        var options = new PricingCatalogueOptions
        {
            Plans = [new PricingPlanOption { Key = "free", Amount = 0m, Currency = "UAH", Period = "month" }]
        };

        Assert.Empty(options.Validate());
    }

    // The rendered half of the same invariant (the shape suggested on #4556 by the #4554 review): what a
    // visitor READS is the number the charge uses. A validator can agree with the domain table and the
    // page still format or select the wrong entry.
    [Fact]
    public void TheRenderedPrices_AreThePricesThatAreCharged()
    {
        WireUp(new PricingCatalogueOptions
        {
            Plans =
            [
                new PricingPlanOption { Key = "pro", Amount = PriceFor(BillingPeriod.Month), Currency = "UAH", Period = "month" },
                new PricingPlanOption { Key = "pro", Amount = PriceFor(BillingPeriod.SixMonth), Currency = "UAH", Period = "sixMonth" },
                new PricingPlanOption { Key = "pro", Amount = PriceFor(BillingPeriod.Year), Currency = "UAH", Period = "year" }
            ]
        });

        var cut = Render<PricingPage>();
        var rendered = cut.FindAll(".pr-amount").Select(e => Digits(e.TextContent)).ToList();

        Assert.Equal(
            new[] { BillingPeriod.Month, BillingPeriod.SixMonth, BillingPeriod.Year }
                .Select(p => Digits(PriceFor(p).ToString("N0", CultureInfo.InvariantCulture))),
            rendered);
    }

    // #4572 — the payer axis. Both payers priced: one labelled group each, inside the SAME card, with the
    // capability list still singular. A second card would duplicate that list to say one different number.
    [Fact]
    public void WithBothPayersPriced_RendersALabelledGroupEach_InOneCard()
    {
        WireUp(BothPayersCatalogue());

        var cut = Render<PricingPage>();

        Assert.Equal(3, cut.FindAll(".pr-tier").Count);
        Assert.Equal(2, cut.FindAll(".pr-price-group").Count);
        Assert.Equal(2, cut.FindAll(".pr-price-for").Count);
        Assert.Equal(6, cut.FindAll(".pr-amount").Count);

        // The capabilities are not duplicated per payer — the whole reason this is one card.
        Assert.Equal(3, cut.FindAll(".pr-tier-pro .pr-cap").Count);
    }

    // With one payer the label would contrast with nothing, and this card carried no such line before the
    // studio price existed — so the pre-#4572 rendering must be byte-for-byte what a one-payer catalogue
    // still produces.
    [Fact]
    public void WithOnlyThePractitionerPriced_RendersNoPayerLabel()
    {
        WireUp(new PricingCatalogueOptions
        {
            Plans =
            [
                new PricingPlanOption { Key = "pro", Amount = PriceFor(BillingPeriod.Month), Currency = "UAH", Period = "month" },
                new PricingPlanOption { Key = "pro", Amount = PriceFor(BillingPeriod.SixMonth), Currency = "UAH", Period = "sixMonth" }
            ]
        });

        var cut = Render<PricingPage>();

        Assert.Empty(cut.FindAll(".pr-price-for"));
        Assert.Equal(2, cut.FindAll(".pr-amount").Count);
    }

    // The defect #4572 closed, asserted as a number rather than as a rendering: a studio owner reading
    // this page must meet 1500/8100/15000, the figures their checkout actually charges — not the
    // practitioner's, which is what the page showed them from #4537 until #4572.
    [Fact]
    public void TheStudioPrices_AreTheOnesAStudioIsCharged()
    {
        WireUp(BothPayersCatalogue());

        var cut = Render<PricingPage>();
        var studio = cut.FindAll(".pr-price-group")[1];

        Assert.Equal(
            new[] { BillingPeriod.Month, BillingPeriod.SixMonth, BillingPeriod.Year }
                .Select(p => Digits(StudioPriceFor(p).ToString("N0", CultureInfo.InvariantCulture))),
            studio.QuerySelectorAll(".pr-amount").Select(e => Digits(e.TextContent)));
    }

    // An entry naming no payer is a practitioner one. Without that default every catalogue written before
    // #4572 — including any deployment not yet re-written — would change meaning under its owner.
    [Fact]
    public void AnEntryWithNoSubject_IsPricedAsAPractitioner()
    {
        var options = new PricingCatalogueOptions
        {
            Plans = [new PricingPlanOption { Key = "pro", Amount = MonthlyPrice, Currency = "UAH", Period = "month" }]
        };

        Assert.Empty(options.Validate());

        var group = Assert.Single(options.FindPayerGroups("pro"));
        Assert.Equal("practitioner", group.Subject);

        // The control: the same amount declared as the STUDIO price is refused, so the assertion above is
        // about the default payer and not about the amount passing whatever payer it is read as.
        options.Plans[0].Subject = "studio";
        Assert.Contains(options.Validate(), f => f.Contains("SubscriptionPlanPricing", StringComparison.Ordinal));
    }

    [Fact]
    public void AnUnknownSubject_IsRejected()
    {
        var options = new PricingCatalogueOptions
        {
            Plans = [new PricingPlanOption { Key = "pro", Subject = "franchise", Amount = MonthlyPrice, Currency = "UAH", Period = "month" }]
        };

        Assert.Contains(options.Validate(), f => f.Contains("franchise", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("month")]
    [InlineData("sixMonth")]
    [InlineData("year")]
    public void AStudioAmountThatDisagreesWithTheChargedPrice_IsRefused(string period)
    {
        var billingPeriod = period switch
        {
            "month" => BillingPeriod.Month,
            "sixMonth" => BillingPeriod.SixMonth,
            _ => BillingPeriod.Year,
        };

        var options = new PricingCatalogueOptions
        {
            Plans =
            [
                new PricingPlanOption
                {
                    Key = "pro",
                    Subject = "studio",
                    // The practitioner figure for the same period — the exact number this page showed a
                    // studio owner before #4572, and the one a copy-paste of the row above reintroduces.
                    Amount = PriceFor(billingPeriod),
                    Currency = "UAH",
                    Period = period
                }
            ]
        };

        Assert.Contains(options.Validate(), f => f.Contains("SubscriptionPlanPricing", StringComparison.Ordinal));

        options.Plans[0].Amount = StudioPriceFor(billingPeriod);
        Assert.Empty(options.Validate());
    }

    private static PricingCatalogueOptions BothPayersCatalogue() => new()
    {
        Plans =
        [
            new PricingPlanOption { Key = "pro", Amount = PriceFor(BillingPeriod.Month), Currency = "UAH", Period = "month" },
            new PricingPlanOption { Key = "pro", Amount = PriceFor(BillingPeriod.SixMonth), Currency = "UAH", Period = "sixMonth" },
            new PricingPlanOption { Key = "pro", Amount = PriceFor(BillingPeriod.Year), Currency = "UAH", Period = "year" },
            new PricingPlanOption { Key = "pro", Subject = "studio", Amount = StudioPriceFor(BillingPeriod.Month), Currency = "UAH", Period = "month" },
            new PricingPlanOption { Key = "pro", Subject = "studio", Amount = StudioPriceFor(BillingPeriod.SixMonth), Currency = "UAH", Period = "sixMonth" },
            new PricingPlanOption { Key = "pro", Subject = "studio", Amount = StudioPriceFor(BillingPeriod.Year), Currency = "UAH", Period = "year" }
        ]
    };

    private static decimal StudioPriceFor(BillingPeriod period) =>
        SubscriptionPlanPricing.PriceFor(SubscriptionSubjectKind.Studio, period).Uah;

    private static decimal MonthlyPrice => PriceFor(BillingPeriod.Month);

    private static decimal PriceFor(BillingPeriod period) =>
        SubscriptionPlanPricing.PriceFor(SubscriptionSubjectKind.Practitioner, period).Uah;

    // The page formats with the AMBIENT culture and a thousands separator, so the assertion compares the
    // digits rather than a separator this test would then be asserting the culture of.
    private static string Digits(string text) => new(text.Where(char.IsDigit).ToArray());

    // D52-X66 / DEC-433 (#12216, layer 11) — the limits are written by number only while the product enforces them.
    [Fact]
    public void WithTheLimitsOn_TheFreeColumnNamesEachLimitByNumber_AndProSaysThereIsNone()
    {
        WireUp(new PricingCatalogueOptions());
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(new OnlyReleaseFlagGate(
            FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.PlatformProLimits));

        var cut = Render<PricingPage>();

        var free = cut.FindAll(".pr-tier:nth-child(2) .pr-cap").Select(r => r.TextContent).ToList();
        Assert.Equal(4, free.Count);
        Assert.Contains(free, r => r.Contains("20 a month"));
        Assert.Contains(free, r => r.Contains("1 a week") && r.Contains("halls for rent — 1"));
        Assert.Contains(free, r => r.Contains("3 products") && r.Contains("on 1 site"));
        var pro = cut.FindAll(".pr-tier-pro .pr-cap").Select(r => r.TextContent).ToList();
        Assert.Contains(pro, r => r.Contains("no limit"));
        Assert.Contains("already started always completes", cut.Find(".pr-tier-pro .pr-tier-footnote").TextContent);
        Assert.DoesNotContain("tariff catalogue — ", cut.Markup);
    }

    private void WireUp(PricingCatalogueOptions options) =>
        Services.AddSingleton<IOptions<PricingCatalogueOptions>>(Options.Create(options));
}
