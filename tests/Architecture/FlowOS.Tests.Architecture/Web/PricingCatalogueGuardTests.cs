using System.Text.Json;
using FlowOS.Modules.Platform.Domain.Subscriptions;

namespace FlowOS.Tests.Architecture.Web;

// #4556 — guards the SHIPPED catalogue, not the class that validates one (same reason as its sibling
// MessengerTemplateCatalogueGuardTests).
//
// PricingCatalogueOptions.Validate() now refuses a catalogue whose paid amount disagrees with
// SubscriptionPlanPricing.PriceFor, and PricingPageTests proves that refusal works on a hand-built
// options object. Neither can prove that the catalogue this repository actually ships agrees with the
// domain table — and the shipped one is the only catalogue a visitor ever reads.
//
// It has drifted before. The six-month price moved 2500 -> 2700 in #4402/#4531, in
// SubscriptionPlanPricing and in the offer text, while nothing connected either to appsettings.json.
// #4554 made that a contract defect rather than a marketing one: the public offer defers to /pricing for
// «the price in effect at the moment of charge», so a stale catalogue misstates a term of the agreement
// a subscriber accepts.
//
// The expected figures are DERIVED from SubscriptionPlanPricing rather than written here as literals. A
// literal would have to be edited by the same hand that re-prices the table, which is precisely the
// remembering this guard exists to replace.
public sealed class PricingCatalogueGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    // "month" | "sixMonth" | "year" in the config vocabulary; BillingPeriod in the domain's.
    private static readonly (string Config, BillingPeriod Domain)[] Periods =
    [
        ("month", BillingPeriod.Month),
        ("sixMonth", BillingPeriod.SixMonth),
        ("year", BillingPeriod.Year),
    ];

    [Fact]
    public void TheShippedCatalogue_AnnouncesExactlyThePriceThatIsCharged()
    {
        var plans = ShippedPlans();

        foreach (var (config, domain) in Periods)
        {
            var entry = plans.SingleOrDefault(p =>
                string.Equals(Text(p, "Key"), "pro", StringComparison.OrdinalIgnoreCase)
                && string.Equals(Text(p, "Period"), config, StringComparison.OrdinalIgnoreCase));

            if (entry.ValueKind is JsonValueKind.Undefined)
                continue;

            var announced = entry.GetProperty("Amount").GetDecimal();
            var charged = SubscriptionPlanPricing.PriceFor(SubscriptionSubjectKind.Practitioner, domain).Uah;

            Assert.True(
                announced == charged,
                $"Pricing:Plans announces {announced} UAH for the {config} period and "
                + $"SubscriptionPlanPricing.PriceFor charges {charged} — /pricing is the page the public "
                + "offer defers to for the price in effect at the moment of charge (#4554), so a visitor "
                + "would be quoted one number and billed another. Re-price appsettings.json and the "
                + "domain table in one change (#4556).");
        }
    }

    // The control for the assertion above: it can only report agreement if it found something to compare.
    // A catalogue with no paid entries at all is a legal state of the page (the honest no-price state) but
    // NOT a legal state of this repository's own appsettings.json, which prices the tier it sells — and a
    // silently empty catalogue would let the guard pass by measuring nothing.
    [Fact]
    public void TheShippedCatalogue_PricesEveryPeriodTheProductSells()
    {
        var priced = ShippedPlans()
            .Where(p => string.Equals(Text(p, "Key"), "pro", StringComparison.OrdinalIgnoreCase))
            .Select(p => Text(p, "Period"))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var missing = Periods.Where(p => !priced.Contains(p.Config)).Select(p => p.Config).ToList();

        Assert.True(
            missing.Count == 0,
            "appsettings.json prices no 'pro' entry for these periods, so /pricing announces nothing for a "
            + "period the checkout will happily charge, and the guard above has nothing to compare:\n  "
            + string.Join("\n  ", missing));
    }

    private static IReadOnlyList<JsonElement> ShippedPlans()
    {
        using var doc = JsonDocument.Parse(
            File.ReadAllText(Path.Combine(RepoRoot, "src/Web/FlowOS.Web/appsettings.json")));

        Assert.True(
            doc.RootElement.TryGetProperty("Pricing", out var pricing),
            "appsettings.json has no 'Pricing' section, so /pricing ships its no-price state — which is a "
            + "supported page state but not a supported state of a repository that sells the tier (#4556).");

        Assert.True(pricing.TryGetProperty("Plans", out var plans), "'Pricing' has no 'Plans'.");

        return plans.EnumerateArray().Select(p => p.Clone()).ToList();
    }

    private static string? Text(JsonElement plan, string property) =>
        plan.TryGetProperty(property, out var value) ? value.GetString() : null;

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;

        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test binary.");
    }
}
