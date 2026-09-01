using System.Globalization;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using Xunit;

namespace FlowOS.Tests.Component;

// #4505 — the regression this guards against: the shipped public offer once denied automatic renewal
// ("автоматично не продовжується" / "does not renew automatically") while SubscriptionBillingScheduler has
// always renewed automatically off-session. Reads the real Markdown LegalDocumentSeeder ships (not a fake
// body), so a future edit that reintroduces the contradiction — or drops the price/cancellation disclosure
// the owner's 2026-08-26 ruling required — fails here rather than only being caught by a human re-reading
// three separate public pages against the scheduler.
public sealed class PublicOfferContentTests
{
    [Theory]
    [InlineData("uk", "автоматично поновлюється")]
    [InlineData("en", "renews automatically")]
    public void StatesAutomaticRenewal_NotItsDenial(string locale, string mustContain)
    {
        var text = ReadOffer(locale);

        Assert.Contains(mustContain, text);
        Assert.DoesNotContain("автоматично не продовжується", text);
        Assert.DoesNotContain("does not renew automatically", text);
    }

    // #4891 — the offer once listed only the Practitioner figures (500/2 700/5 000 ₴), which
    // contradicted the Studio tariff sold on /pricing (1 500/8 100/15 000 ₴): a Studio buyer would be
    // charged one set of numbers and read another in the document they accepted. Rather than listing
    // both tariffs — which would need editing on every re-price — the offer states only the
    // "current /pricing price applies" rule (already asserted below) and carries no period price
    // literal at all. Assert every SubscriptionPlanPricing figure, for both subject kinds, is absent so
    // a reintroduced literal — for either tariff — fails here instead of only being caught by a human
    // re-reading /offer against /pricing.
    [Theory]
    [InlineData("uk")]
    [InlineData("en")]
    public void DoesNotListAnyPeriodPriceLiteral_OnlyThePricingPageRuleApplies(string locale)
    {
        var text = ReadOffer(locale);

        foreach (var subject in new[] { SubscriptionSubjectKind.Practitioner, SubscriptionSubjectKind.Studio })
        {
            foreach (var period in new[] { BillingPeriod.Month, BillingPeriod.SixMonth, BillingPeriod.Year })
            {
                var price = SubscriptionPlanPricing.PriceFor(subject, period);
                Assert.True(price.Kopecks % 100 == 0, $"{subject}/{period} priced at {price} has a fractional part FormatUah cannot represent — update this test's formatting before trusting it.");
                Assert.DoesNotContain(FormatUah(price.Uah, locale), text);
            }
        }
    }

    private static string FormatUah(decimal uah, string locale)
    {
        var grouped = uah.ToString("#,0", CultureInfo.InvariantCulture);
        // uk.md groups with a plain space (500 000), en.md with a comma (500,000) — the same two
        // conventions PlanComparisonPage.FormatPrice already renders for the billing plans page.
        return (locale == "uk" ? grouped.Replace(",", " ") : grouped) + " ₴";
    }

    [Theory]
    [InlineData("uk", "скасувати підписку самостійно")]
    [InlineData("en", "cancel a subscription at any time, on their own")]
    public void DescribesSelfServiceCancellation_NotContactTheSeller(string locale, string mustContain)
    {
        var text = ReadOffer(locale);

        Assert.Contains(mustContain, text);
    }

    // #4891 — the "Seller" section once promised an address for correspondence on /contacts, but that
    // page (per the owner's 2026-09-01 ruling — there is no office) lists only registration details and
    // contact channels, never a physical address. A buyer chasing that promise would find nothing.
    [Theory]
    [InlineData("uk", "адреса для")]
    [InlineData("en", "address for correspondence")]
    public void DoesNotPromiseAnAddress_ContactsPageHasNone(string locale, string mustNotContain)
    {
        var text = ReadOffer(locale);

        Assert.DoesNotContain(mustNotContain, text);
    }

    private static string ReadOffer(string locale)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Legal", $"public-offer.{locale}.md");
        Assert.True(File.Exists(path), $"'{path}' must ship as Content with CopyToOutputDirectory.");
        return File.ReadAllText(path);
    }
}
