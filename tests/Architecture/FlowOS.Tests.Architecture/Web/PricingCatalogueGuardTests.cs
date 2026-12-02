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

    // #4572 — and the payer axis, because the price is keyed on (subject, period). A guard that checked
    // only the practitioner reported agreement about a catalogue quoting a studio the wrong number.
    // An entry naming no subject is a practitioner one (PricingCatalogueOptions.DefaultSubject).
    private static readonly (string Config, SubscriptionSubjectKind Domain)[] Payers =
    [
        ("practitioner", SubscriptionSubjectKind.Practitioner),
        ("studio", SubscriptionSubjectKind.Studio),
    ];

    [Fact]
    public void TheShippedCatalogue_AnnouncesExactlyThePriceThatIsCharged()
    {
        foreach (var (payer, subject) in Payers)
            foreach (var (config, domain) in Periods)
            {
                var entries = ProEntriesFor(payer, config);

                Assert.True(
                    entries.Count <= 1,
                    $"Pricing:Plans carries {entries.Count} 'pro' entries for {payer}/{config}. Several "
                    + "entries per key are legal (#4166 — one per period, #4572 — one per payer), several "
                    + "for the SAME payer and period are not: /pricing renders both, so the card quotes one "
                    + "price twice.");

                // An announced price must agree; an OMITTED one is the honest no-price state and is left
                // alone. Read defensively rather than with GetProperty/GetDecimal: an absent Amount is legal
                // and a string amount ("2700") binds fine through IConfiguration, so neither may reach this
                // as an exception in place of the message below.
                if (entries.Count == 0 || Amount(entries[0]) is not { } announced)
                    continue;

                var charged = SubscriptionPlanPricing.PriceFor(subject, domain).Uah;

                Assert.True(
                    announced == charged,
                    $"Pricing:Plans announces {announced} UAH to a {payer} for the {config} period and "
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
    [Theory]
    [InlineData("practitioner")]
    [InlineData("studio")]
    public void TheShippedCatalogue_AnnouncesEitherEveryPeriodOrNone(string payer)
    {
        var announced = Periods.Where(p => ProEntriesFor(payer, p.Config).Any(e => Amount(e) is not null))
            .Select(p => p.Config)
            .ToList();

        if (announced.Count == 0)
            return;

        var missing = Periods.Select(p => p.Config).Except(announced, StringComparer.OrdinalIgnoreCase).ToList();

        Assert.True(
            missing.Count == 0,
            $"Pricing:Plans announces a 'pro' price to a {payer} for " + string.Join(", ", announced)
            + " but not for " + string.Join(", ", missing)
            + " — the checkout charges every period, so /pricing would bill for one it never quoted "
            + "(#4556). Price them all, or none.");
    }

    // #4572 — the studio price is not optional decoration. The studio checkout is LIVE
    // (PlanComparisonBody purchases for a tenant on /admin/settings/billing/plans — a Studio subject — and for the teacher
    // herself on /practitioner/settings/billing/plans, #11976), and this page's own lead
    // calls FlowOS «платформа для практиків і студій» — so a catalogue that prices only the practitioner
    // quotes every studio owner a number that is a third of their actual bill. That is the defect #4572
    // closed, and this is what stops it coming back by omission rather than by a wrong figure.
    [Fact]
    public void TheShippedCatalogue_PricesTheStudioPayerToo()
    {
        var practitioner = Periods.Any(p => ProEntriesFor("practitioner", p.Config).Any(e => Amount(e) is not null));
        var studio = Periods.Any(p => ProEntriesFor("studio", p.Config).Any(e => Amount(e) is not null));

        Assert.True(
            studio || !practitioner,
            "Pricing:Plans announces a practitioner price and no studio one. The studio checkout charges "
            + "SubscriptionPlanPricing.PriceFor(Studio, …) — 3x the practitioner rate — so /pricing would "
            + "quote a studio owner the practitioner's number (#4572). Price both payers, or neither.");
    }

    // A subject-less entry is a practitioner one, per PricingCatalogueOptions.DefaultSubject — so the
    // practitioner query must match both spellings, or every pre-#4572 catalogue reads as unpriced.
    private static IReadOnlyList<JsonElement> ProEntriesFor(string payer, string period) =>
        ShippedPlans()
            .Where(p => string.Equals(Text(p, "Key"), "pro", StringComparison.OrdinalIgnoreCase)
                && string.Equals(Subject(p), payer, StringComparison.OrdinalIgnoreCase)
                && string.Equals(Text(p, "Period"), period, StringComparison.OrdinalIgnoreCase))
            .ToList();

    private static string Subject(JsonElement plan) => Text(plan, "Subject") ?? "practitioner";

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
