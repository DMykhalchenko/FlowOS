// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Memberships.Application.Queries;

namespace FlowOS.Web.Memberships;

/// <summary>
/// #14003 — a plan of a space as the person who may buy it sees it, and where their newest attempt at it stands. Facts only; the words are the UI library's.
/// </summary>
public sealed record PlanOfferDto(
    string SpaceName,
    MembershipPlanDto Plan,
    bool IsOpen,
    // Set only while the space sells nothing yet and has said when it opens.
    DateTimeOffset? OpensAtUtc,
    bool AcceptsAtTheSpace,
    bool AcceptsCard,
    // The plan is sold as a gift too.
    bool IsGiftable,
    string? BuyerName,
    string? BuyerPhoneMasked,
    // The person holds a membership of this space until this moment.
    DateTimeOffset? ActiveUntilUtc,
    PlanAttemptDto? Attempt,
    // The person's own newest purchase of this plan, when it is a gift whose payment by card is not finished.
    PlanGiftDto? Gift = null);

/// <summary>The person's newest purchase of this plan for themselves: the terms they agreed to, never the plan's of today. One whose card was refused, or whose payment expired, is not told.</summary>
public sealed record PlanAttemptDto(
    MembershipPurchaseDto Purchase,
    // A payment by card was begun and is not finished: it is continued, never started anew.
    bool CardBegun,
    // Of the membership the purchase gave, while it is active.
    DateTimeOffset? ValidUntilUtc,
    // The money landed and the membership is not given yet: there is nothing left to pay.
    bool Paid = false);

/// <summary>#14114 — the payment provider's page of a purchase. No address = the money has landed already and nothing is left to pay.</summary>
public sealed record PlanCheckoutDto(string? PayUrl)
{
    // A record writes out every member, and whoever holds the address can open the payment: it must not reach a log.
    public override string ToString() => nameof(PlanCheckoutDto);
}

/// <summary>#14033 — a gift the person buys: the purchase with its words, and once the money landed the gift itself.</summary>
public sealed record PlanGiftDto(
    MembershipPurchaseDto Purchase,
    // A payment by card was begun and nothing refused it. An unfinished purchase without one was refused by the bank, or its payment expired.
    bool CardBegun,
    // Opens the gift for whoever holds it, so it is answered to its buyer only, and only while the gift can be activated.
    string? Code,
    DateTimeOffset? ValidUntilUtc,
    // The money landed and the gift is not made yet: there is nothing left to pay, so the payment is neither continued nor offered anew.
    bool Paid = false)
{
    // A record writes out every member, and the code must not reach a log.
    public override string ToString() => $"{nameof(PlanGiftDto)} {Purchase.Id} {Purchase.Status}";
}
