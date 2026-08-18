using Microsoft.Extensions.Options;

namespace FlowOS.Web.Pricing;

// #4151 — the owner-supplied half of the public /pricing page, bound from the "Pricing" config
// section. Canon: docs/ui/pages/pricing/spec.md.
//
// Why configuration and not code: concrete plan names, prices and free-tier thresholds are an
// UNRATIFIED owner decision (open-core-boundary-blueprint.md §7.2 "Values are a pricing decision —
// owner/product owns them"; packaging-pricing-entitlement-ux.md "Concrete plan names and prices are
// a business/product decision held outside this spec"). The page's STRUCTURE is canon; only the
// numbers and the merchant requisites are data.
//
// Everything here is optional on purpose. Absent values do not degrade into a placeholder — the page
// renders its honest no-price state and omits every requisite row it has no value for, because on a
// surface an acquirer reviews, a fake price contradicts the checkout and an empty requisite reads as
// a missing legal entity.
public sealed class PricingCatalogueOptions
{
    public const string SectionName = "Pricing";

    // Keyed by PricingPlanOption.Key ("free" / "pro") — the key selects which tier's price line is
    // filled, never which tiers exist. The tiers are canon; a config that names an unknown key is
    // simply not matched by any tier.
    public IList<PricingPlanOption> Plans { get; set; } = [];

    public PricingMerchantOptions Merchant { get; set; } = new();

    public PricingPlanOption? FindPlan(string key) =>
        Plans.FirstOrDefault(p => string.Equals(p.Key, key, StringComparison.OrdinalIgnoreCase));

    // The only currency this page can describe. The disclosure block states, as a fact an acquirer will
    // check, that the card is charged in hryvnia — so a plan priced in anything else would render an
    // amount three inches above a sentence contradicting it, on the one surface whose entire purpose is
    // that the page and the charge agree. Supporting a second currency is writing that copy, not
    // widening this constant.
    public const string SupportedCurrency = "UAH";

    private static readonly string[] KnownKeys = ["free", "pro"];
    private static readonly string[] KnownPeriods = ["month", "year"];

    // Bound with ValidateOnStart: a malformed catalogue must fail the HOST, not the render. /pricing is
    // anonymous, so a lazily-thrown binding error would surface as a 500 on a public page — and on this
    // page specifically, to whoever the acquirer sent to look at it.
    public IEnumerable<string> Validate()
    {
        foreach (var plan in Plans)
        {
            if (!KnownKeys.Contains(plan.Key, StringComparer.OrdinalIgnoreCase))
                yield return $"Pricing:Plans — unknown plan key '{plan.Key}'. Known keys: {string.Join(", ", KnownKeys)}.";

            if (plan.Amount is < 0)
                yield return $"Pricing:Plans:{plan.Key} — Amount must not be negative.";

            if (!string.Equals(plan.Currency, SupportedCurrency, StringComparison.OrdinalIgnoreCase))
                yield return $"Pricing:Plans:{plan.Key} — Currency '{plan.Currency}' is not supported. The /pricing disclosure block states the charge is in {SupportedCurrency}; another currency needs that copy rewritten first.";

            if (!KnownPeriods.Contains(plan.Period, StringComparer.OrdinalIgnoreCase))
                yield return $"Pricing:Plans:{plan.Key} — Period '{plan.Period}' is not one of: {string.Join(", ", KnownPeriods)}.";
        }
    }
}

public sealed class PricingPlanOption
{
    // "free" or "pro" — matched case-insensitively against the canon tiers.
    public string Key { get; set; } = string.Empty;

    // Null means "not announced yet", which is a different statement from 0. The free tier is
    // legitimately 0 and is rendered as such; a null Pro amount renders no price at all.
    public decimal? Amount { get; set; }

    // ISO 4217. UAH by default — the acquirer review is Ukrainian and a price without a currency is
    // not a price.
    public string Currency { get; set; } = "UAH";

    // "month" | "year". Anything else renders no period suffix rather than echoing raw config at a
    // user (page-canon: no technical values on screen).
    public string Period { get; set; } = "month";
}

public sealed class PricingMerchantOptions
{
    // The legal entity, not the brand. A reviewer looks for this specifically.
    public string? LegalName { get; set; }

    // ЄДРПОУ (company) or РНОКПП/ІПН (ФОП).
    public string? RegistrationId { get; set; }

    public string? Address { get; set; }

    public string? Email { get; set; }

    public string? Phone { get; set; }

    // Free-form support hours, e.g. "Пн–Пт, 10:00–18:00 (UTC+2/+3)".
    public string? SupportHours { get; set; }

    // Tax treatment stated rather than inferred, e.g. "Без ПДВ (єдиний податок, 3 група)".
    public string? TaxNote { get; set; }

}

// Surfaces WHICH rule failed. A gate that only says "invalid configuration" sends the next person
// reading a startup crash back to the source to find out what it was checking.
public sealed class PricingCatalogueOptionsValidator : IValidateOptions<PricingCatalogueOptions>
{
    public ValidateOptionsResult Validate(string? name, PricingCatalogueOptions options)
    {
        var failures = options.Validate().ToArray();

        return failures.Length == 0
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(failures);
    }
}
