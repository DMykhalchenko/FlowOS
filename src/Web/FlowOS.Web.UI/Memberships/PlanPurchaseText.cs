// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.Aggregates;
using FlowOS.Web.Localization;
using FlowOS.Web.Payments;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Memberships;

/// <summary>The words of buying a plan of a space (board BuyPlan), one wording for the page of the site and the screen of the app (#14003).</summary>
internal static class PlanPurchaseText
{
    public static string Title(MembershipPlanDto plan, IStringLocalizer<PublicResource> words) => plan.IsUnlimited || plan.VisitCount <= 0
        ? plan.Name
        : UkrainianPlurals.Plural(words, "StudioHome.PlanVisits", plan.VisitCount);

    public static string Title(MembershipPurchaseDto purchase, IStringLocalizer<PublicResource> words) => purchase.IsUnlimited || purchase.VisitCount <= 0
        ? purchase.PlanName
        : UkrainianPlurals.Plural(words, "StudioHome.PlanVisits", purchase.VisitCount);

    /// <summary>Why a plan could not be bought, by the domain's code.</summary>
    public static string Refusal(string? code, IStringLocalizer<PublicResource> words) => words[code switch
    {
        // BOTH plan refusals, and the commoner one is the easy one to miss: plan_not_found is what a stale bookmark, a deleted plan or another studio's id produces.
        DomainErrorCodes.Membership.PlanNotFound => "Purchase.Error.PlanNotFound",
        DomainErrorCodes.Membership.PlanNotAvailable => "Purchase.Error.PlanWithdrawn",
        // Inherited from the booking route deliberately, so the two cannot drift (#3881): to a client a missing credential and an incomplete one are the same event.
        ProviderNotConnected or DomainErrorCodes.Payment.LiqPayPublicKeyMissing => "Purchase.Error.PaymentUnavailable",
        // Its own copy: a seeded demo tenant is publicly listable like any real studio, and «try later» would invite a wait for something that will never happen.
        DomainErrorCodes.Payment.LiqPayDemoCredential => "Purchase.Error.PaymentDemoTenant",
        DomainErrorCodes.Membership.PlanNotGiftable => "Purchase.Gift.Error.NotGiftable",
        _ => "Purchase.Error.Generic",
    }];

    private const string ProviderNotConnected = "payment.provider_not_connected";

    public static string Day(DateTimeOffset instant, StudioTime time) => time.ToDisplay(instant).ToString("d MMMM yyyy", CultureInfo.CurrentCulture);

    /// <summary>What the offer promises before the gift exists: the day of payment in the space's calendar plus the plan's months (D52-X39d).</summary>
    public static string GiftWorksUntil(DateTimeOffset paidAt, int months, StudioTime time) =>
        MembershipGift.LastDay(DateOnly.FromDateTime(time.ToDisplay(paidAt).Date), months).ToString("d MMMM yyyy", CultureInfo.CurrentCulture);

    /// <summary>D52-X39d — the one fiscal receipt of a gift says what was prepaid. Its wording is the Ukrainian receipt's, whatever language the buyer reads.</summary>
    public static string GiftReceipt(string planName, IStringLocalizer<PublicResource> words)
    {
        var reader = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("uk");
        try
        {
            return words["Purchase.Gift.ReceiptDescription", planName].Value;
        }
        finally
        {
            CultureInfo.CurrentUICulture = reader;
        }
    }

    public static string PriceLine(MembershipPlanDto plan, IStringLocalizer<PublicResource> words)
        => PriceLine(plan.PriceKopecks, plan.VisitCount, plan.IsUnlimited, plan.ValidityDays, plan.FirstVisitStartWithinDays, asGift: false, words);

    /// <summary>One line: the price, the price of a visit and the term. The price of a visit is printed only when it comes out in whole kopecks — a rounded number would be a claim the space never wrote.</summary>
    public static string PriceLine(long priceKopecks, int visitCount, bool isUnlimited, int validityDays, int? firstVisitWithinDays, bool asGift, IStringLocalizer<PublicResource> words)
    {
        var parts = new List<string> { PublicPriceDisplay.Format(priceKopecks) };
        if (!isUnlimited && visitCount > 0 && priceKopecks % visitCount == 0)
            parts.Add(words["Purchase.PerVisit", PublicPriceDisplay.Format(priceKopecks / visitCount)]);
        if (isUnlimited && asGift)
            parts.Add(words["Purchase.Gift.AllClasses"]);
        // A gift's term never runs from the payment: it starts at activation (D52-X39c), so «від дня оплати» would be false there.
        parts.Add(firstVisitWithinDays is null
            ? words[asGift ? "Purchase.Gift.Validity" : "Purchase.Validity", validityDays]
            : words["Purchase.ValidityFirstVisit", validityDays]);
        return string.Join(" · ", parts);
    }

    /// <summary>An unlimited plan holds no visits by construction (#3096), so the two are one line: «0 занять» is never printed beside «Безліміт».</summary>
    public static string Visits(int visitCount, bool isUnlimited, IStringLocalizer<PublicResource> words) => isUnlimited
        ? words["Purchase.Terms.Unlimited"]
        : UkrainianPlurals.Plural(words, "StudioHome.PlanVisits", visitCount);

    /// <summary>DEC-419 (#10848): a plan that starts the term at the first visit says so — and the latest start — before the money moves.</summary>
    public static string Validity(int validityDays, int? firstVisitWithinDays, IStringLocalizer<PublicResource> words) => firstVisitWithinDays is { } within
        ? words["Purchase.Terms.ValidityFirstVisit", validityDays, within]
        : words["Purchase.Terms.Validity", validityDays];

    /// <summary>
    /// «Олена Коваль · ••• 12 45», as the board draws it: the last four digits in pairs behind three dots, whatever the number's country.
    /// An account with no name arrives with the mask as its name and no masked phone, so the mask is looked for in either.
    /// </summary>
    public static string Buyer(string displayName, string? phoneMasked)
    {
        var name = IsMask(displayName) ? string.Empty : displayName;
        var mask = BoardMask(phoneMasked) ?? BoardMask(displayName);
        return (name, mask) switch
        {
            ({ Length: > 0 }, not null) => $"{name} · {mask}",
            ({ Length: > 0 }, null) => name,
            _ => mask ?? displayName,
        };
    }

    private static bool IsMask(string value) => value.Contains('•');

    private static string? BoardMask(string? value)
    {
        if (value is null || !IsMask(value))
            return null;

        var digits = new string([.. value.Where(char.IsDigit)]);
        return digits.Length < 4 ? value : $"••• {digits[^4..^2]} {digits[^2..]}";
    }
}
