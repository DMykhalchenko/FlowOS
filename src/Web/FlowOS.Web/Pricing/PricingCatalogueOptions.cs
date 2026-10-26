// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Subscriptions;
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

    // Keyed by PricingPlanOption.Key ("free" / "pro") — the key selects which tier's price line(s) are
    // filled, never which tiers exist. The tiers are canon; a config that names an unknown key is
    // refused by Validate() rather than silently matching nothing. A key may appear more than once, one
    // entry per period (#4166) — "pro" priced monthly and again for six/twelve months is multiple
    // entries sharing a key, NOT a second tier. That distinction is the whole of #4402: 500/2700/5000
    // (originally read as 500/2500/5000 under DEC-088) are the three PERIODS of the one paid tier, and
    // reading them as three tiers is what DEC-088 did.
    public IList<PricingPlanOption> Plans { get; set; } = [];

    public PricingMerchantOptions Merchant { get; set; } = new();

    // Every entry for the key, ordered by KnownPeriods so the page never has to re-decide month-before-
    // year itself. An entry whose Period is not recognised sorts last rather than throwing here —
    // Validate() is what refuses it at startup.
    public IReadOnlyList<PricingPlanOption> FindPlans(string key) =>
        Plans.Where(p => string.Equals(p.Key, key, StringComparison.OrdinalIgnoreCase))
            .OrderBy(p => PeriodRank(p.Period))
            .ToList();

    private static int PeriodRank(string period)
    {
        var index = Array.IndexOf(KnownPeriods, period);
        return index < 0 ? KnownPeriods.Length : index;
    }

    // #4572 — the priced payers for a key, practitioner before studio, each with that payer's own period
    // stack. A payer is NOT a tier: the key, the capability list and the disclosure block stay singular,
    // because #4537 split the PRICE by payer and not the product (every Pro gate calls the plan-agnostic
    // GrantsPro, so both payers buy identically the same capabilities).
    //
    // One priced payer yields one group, which is how the card rendered before this existed — the caller
    // decides from the group count whether a label would contrast with anything.
    public IReadOnlyList<PricingPayerGroup> FindPayerGroups(string key) =>
        FindPlans(key)
            .Where(p => p.Amount is not null)
            .GroupBy(p => NormaliseSubject(p.Subject), StringComparer.OrdinalIgnoreCase)
            .OrderBy(g => SubjectRank(g.Key))
            .Select(g => new PricingPayerGroup(g.Key, g.ToList()))
            .ToList();

    private static int SubjectRank(string subject)
    {
        var index = Array.IndexOf(KnownSubjects, subject);
        return index < 0 ? KnownSubjects.Length : index;
    }

    // An entry that names no payer is a practitioner one. That default is what keeps every catalogue
    // written before #4572 — and every deployment that has not been re-written since — meaning exactly
    // what it meant then, rather than silently becoming an unpriced or unknown payer.
    public const string DefaultSubject = "practitioner";

    private static string NormaliseSubject(string? subject) =>
        string.IsNullOrWhiteSpace(subject) ? DefaultSubject : subject;

    // The only currency this page can describe. The disclosure block states, as a fact an acquirer will
    // check, that the card is charged in hryvnia — so a plan priced in anything else would render an
    // amount three inches above a sentence contradicting it, on the one surface whose entire purpose is
    // that the page and the charge agree. Supporting a second currency is writing that copy, not
    // widening this constant.
    public const string SupportedCurrency = "UAH";

    // There is ONE paid tier, so there are two keys (#4402, owner 2026-08-26 correcting DEC-088).
    // "starter"/"business" are deliberately absent, and their absence is enforced rather than ignored:
    // a config naming one fails startup instead of being silently dropped by a page that would not
    // render it. This matches what the code has always actually done — every gate calls
    // IProEntitlementQuery.IsProAsync → Subscription.GrantsPro, which reads Status and never Plan, and
    // renewals price by BillingPeriod (SubscriptionPlanPricing.PriceFor, #4531), matching the period the
    // subject purchased. The tier-rank
    // machinery (#4476) exists but has no call site, so no tier has ever granted more than another.
    private static readonly string[] KnownKeys = ["free", "pro"];
    private static readonly string[] KnownPeriods = ["month", "sixMonth", "year"];

    // #4572 — WHO pays, mirroring SubscriptionSubjectKind. Ordered as the card renders them: the
    // practitioner price is the smaller one and the one this page has always shown.
    private static readonly string[] KnownSubjects = [DefaultSubject, "studio"];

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

            if (!KnownSubjects.Contains(NormaliseSubject(plan.Subject), StringComparer.OrdinalIgnoreCase))
                yield return $"Pricing:Plans:{plan.Key} — Subject '{plan.Subject}' is not one of: {string.Join(", ", KnownSubjects)}. A payer is who the price is FOR, mirroring SubscriptionSubjectKind — not a tier.";

            // #4556 — the amount announced here and the amount LiqPay charges are the same number, or the
            // host does not start. They were two independently edited copies with no code path between
            // them, and they drifted silently once already: the six-month price moved 2500 -> 2700 in
            // #4402/#4531 (SubscriptionPlanPricing and the offer text) while this file's own comment still
            // said 2500. #4554 made that more than a marketing mismatch — the public offer defers to
            // /pricing for «the price in effect at the moment of charge», so a stale catalogue misstates a
            // contract term.
            //
            // This does NOT hard-code the price here (canon: docs/ui/pages/pricing/spec.md — the catalogue
            // stays owner-supplied configuration, and an OMITTED price is still legal, that being the
            // honest no-price state). It only refuses a catalogue that CONTRADICTS the domain table both
            // the initial purchase (StartSubscriptionPurchaseHandler) and every renewal
            // (InitiateSubscriptionChargeHandler) read.
            //
            // #4572 — compared PER PAYER. Until that issue this rule only ever asked about the
            // Practitioner, and so certified as agreeing a catalogue that quoted a studio 2 700 UAH for
            // six months while the live studio checkout charged 8 100: a guard that measures one of two
            // shipped subjects reports agreement it has not checked.
            //
            // Gated on the currency too, not only the key and the period: for a EUR entry the currency
            // rule above has already named the real fault, and comparing its amount against a hryvnia
            // figure would add a second failure whose advice («re-price the domain table») is wrong for it.
            if (IsPaidKey(plan.Key)
                && string.Equals(plan.Currency, SupportedCurrency, StringComparison.OrdinalIgnoreCase)
                && plan.Amount is { } amount
                && MapPeriod(plan.Period) is { } billingPeriod
                && MapSubject(plan.Subject) is { } subjectKind)
            {
                var charged = SubscriptionPlanPricing.PriceFor(subjectKind, billingPeriod).Uah;

                if (amount != charged)
                    yield return $"Pricing:Plans:{plan.Key}:{NormaliseSubject(plan.Subject)}:{plan.Period} — Amount {amount} does not match {charged}, the price actually charged to that payer for that period (SubscriptionPlanPricing.PriceFor). /pricing is the page the public offer defers to for the price in effect at the moment of charge, so the two may not disagree — re-price the domain table and this catalogue in one change, or omit the amount to render the no-price state.";
            }
        }
    }

    private static bool IsPaidKey(string key) => string.Equals(key, "pro", StringComparison.OrdinalIgnoreCase);

    // The config vocabulary ("sixMonth") is not the domain's (BillingPeriod.SixMonth), and it is bound
    // from JSON, so it is matched rather than parsed. An unrecognised period returns null and is left to
    // the KnownPeriods rule above to report — a period this cannot map has already failed.
    // Same matching as MapPeriod, on the payer axis. An unrecognised payer returns null and is left to
    // the KnownSubjects rule above to report.
    private static SubscriptionSubjectKind? MapSubject(string? subject) => NormaliseSubject(subject).ToLowerInvariant() switch
    {
        DefaultSubject => SubscriptionSubjectKind.Practitioner,
        "studio" => SubscriptionSubjectKind.Studio,
        _ => null,
    };

    private static BillingPeriod? MapPeriod(string period) => period?.ToLowerInvariant() switch
    {
        "month" => BillingPeriod.Month,
        "sixmonth" => BillingPeriod.SixMonth,
        "year" => BillingPeriod.Year,
        _ => null,
    };
}

public sealed class PricingPlanOption
{
    // "free" or "pro" — matched case-insensitively against the canon tiers (KnownKeys above).
    public string Key { get; set; } = string.Empty;

    // Null means "not announced yet", which is a different statement from 0. The free tier is
    // legitimately 0 and is rendered as such; a null Pro amount renders no price at all.
    public decimal? Amount { get; set; }

    // ISO 4217. UAH by default — the acquirer review is Ukrainian and a price without a currency is
    // not a price.
    public string Currency { get; set; } = "UAH";

    // "month" | "sixMonth" | "year". Anything else renders no period suffix rather than echoing raw
    // config at a user (page-canon: no technical values on screen).
    public string Period { get; set; } = "month";

    // #4572 — WHO this price is for: "practitioner" (the default, and what every pre-#4572 catalogue
    // means) or "studio". It mirrors SubscriptionSubjectKind, which is what the charge is keyed on; it is
    // not a tier, and the plan Key is unchanged by it.
    public string Subject { get; set; } = PricingCatalogueOptions.DefaultSubject;
}

// One payer's price stack within a tier's card. Named rather than a tuple because the page renders the
// Subject as a label and iterates Plans as rows, and a positional item would make both read as noise.
public sealed record PricingPayerGroup(string Subject, IReadOnlyList<PricingPlanOption> Plans);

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

    // #7595 / DEC-327 — the platform's Telegram support bot: a username («flowos_support_bot», with or
    // without «@») or a full t.me link. Empty = the row is omitted, like every other row here.
    public string? SupportBot { get; set; }

    // Where «Відгук про FlowOS» leads. A path of this site by default; kept here so /contacts has one
    // source for every way to reach the operator instead of a second place to edit.
    public string FeedbackUrl { get; set; } = "/feedback";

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
