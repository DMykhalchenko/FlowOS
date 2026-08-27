using System.Globalization;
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
        foreach (var (config, domain) in Periods)
        {
            var entries = ProEntriesFor(config);

            Assert.True(
                entries.Count <= 1,
                $"Pricing:Plans carries {entries.Count} 'pro' entries for the {config} period. Several "
                + "entries per key are legal (#4166 — one per period), several for the SAME period are "
                + "not: /pricing renders both, so the page quotes one price twice.");

            // An announced price must agree; an OMITTED one is the honest no-price state and is left
            // alone. Read defensively rather than with GetProperty/GetDecimal: an absent Amount is legal
            // and a string amount ("2700") binds fine through IConfiguration, so neither may reach this
            // as an exception in place of the message below.
            if (entries.Count == 0 || Amount(entries[0]) is not { } announced)
                continue;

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

    // The control for the assertion above, which would otherwise be able to pass by measuring nothing.
    //
    // It deliberately does NOT require this repository to ship prices at all: an unpriced catalogue is the
    // honest no-price state, and #1080 publishes this tree open-core, where the owner's amounts are exactly
    // what a fork strips (`open-core-boundary-blueprint.md` §7.2). What it refuses is a PARTIAL
    // announcement — some periods priced and others not — because the checkout charges all three, so a
    // period with no announced price is one a visitor is billed for without ever having been quoted.
    [Fact]
    public void TheShippedCatalogue_AnnouncesEitherEveryPeriodOrNone()
    {
        var announced = Periods.Where(p => ProEntriesFor(p.Config).Any(e => Amount(e) is not null))
            .Select(p => p.Config)
            .ToList();

        if (announced.Count == 0)
            return;

        var missing = Periods.Select(p => p.Config).Except(announced, StringComparer.OrdinalIgnoreCase).ToList();

        Assert.True(
            missing.Count == 0,
            "Pricing:Plans announces a 'pro' price for " + string.Join(", ", announced)
            + " but not for " + string.Join(", ", missing)
            + " — the checkout charges every period, so /pricing would bill for one it never quoted "
            + "(#4556). Price them all, or none.");
    }

    private static IReadOnlyList<JsonElement> ProEntriesFor(string period) =>
        ShippedPlans()
            .Where(p => string.Equals(Text(p, "Key"), "pro", StringComparison.OrdinalIgnoreCase)
                && string.Equals(Text(p, "Period"), period, StringComparison.OrdinalIgnoreCase))
            .ToList();

    private static IReadOnlyList<JsonElement> ShippedPlans()
    {
        using var doc = JsonDocument.Parse(
            File.ReadAllText(Path.Combine(RepoRoot, "src/Web/FlowOS.Web/appsettings.json")));

        // No section at all is the no-price state, not a failure — see the control test's comment.
        if (!doc.RootElement.TryGetProperty("Pricing", out var pricing)
            || !pricing.TryGetProperty("Plans", out var plans)
            || plans.ValueKind is not JsonValueKind.Array)
        {
            return [];
        }

        return plans.EnumerateArray().Select(p => p.Clone()).ToList();
    }

    // IConfiguration binds "2700" and 2700 alike, so both are read here; anything else is reported as an
    // absent amount rather than throwing, and the shape rules belong to PricingCatalogueOptions.Validate().
    private static decimal? Amount(JsonElement plan)
    {
        if (!plan.TryGetProperty("Amount", out var value))
            return null;

        return value.ValueKind switch
        {
            JsonValueKind.Number => value.GetDecimal(),
            JsonValueKind.String when decimal.TryParse(
                value.GetString(), NumberStyles.Number, CultureInfo.InvariantCulture, out var parsed) => parsed,
            _ => null,
        };
    }

    private static string? Text(JsonElement plan, string property) =>
        plan.TryGetProperty(property, out var value) && value.ValueKind is JsonValueKind.String
            ? value.GetString()
            : null;

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;

        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test binary.");
    }
}
