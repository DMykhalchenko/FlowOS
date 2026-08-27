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

    // Derives the expected figures from SubscriptionPlanPricing.PriceFor — the SAME table the renewal
    // charge itself reads (#4531) — rather than a literal copy, so a future re-price (as already happened
    // once, 2500->2700 in #4402/#4531) fails this test until the offer's Markdown is updated too, instead
    // of shipping a stale price in a live legal document with green CI.
    [Theory]
    [InlineData("uk")]
    [InlineData("en")]
    public void DisclosesThePricePerPeriod_MatchingSubscriptionPlanPricing(string locale)
    {
        var text = ReadOffer(locale);

        foreach (var period in new[] { BillingPeriod.Month, BillingPeriod.SixMonth, BillingPeriod.Year })
        {
            // The public offer covers the Practitioner subscription only (#4537's Studio rate is not yet
            // publicly offered — billing can charge it, but /pricing and this legal document stay scoped to
            // the practitioner subject until #4572 ships the studio offer).
            var price = SubscriptionPlanPricing.PriceFor(SubscriptionSubjectKind.Practitioner, period);
            // "#,0" rounds to whole hryvnia — silent for a value that is one today, but a future price
            // with a fractional kopeck part (2700.50) would round to "2 700" and still match the document,
            // masking the exact discrepancy this test exists to catch. Fail loudly on that instead of
            // formatting past it (review finding on #4554).
            Assert.True(price.Kopecks % 100 == 0, $"{period} priced at {price} has a fractional part FormatUah cannot represent — update this test's formatting before trusting it.");
            Assert.Contains(FormatUah(price.Uah, locale), text);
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

    private static string ReadOffer(string locale)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Legal", $"public-offer.{locale}.md");
        Assert.True(File.Exists(path), $"'{path}' must ship as Content with CopyToOutputDirectory.");
        return File.ReadAllText(path);
    }
}
