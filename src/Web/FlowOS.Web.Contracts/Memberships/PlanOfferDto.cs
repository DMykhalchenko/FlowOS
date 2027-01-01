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
    // The plan is sold as a gift too; only the web has that.
    bool IsGiftable,
    string? BuyerName,
    string? BuyerPhoneMasked,
    // The person holds a membership of this space until this moment.
    DateTimeOffset? ActiveUntilUtc,
    PlanAttemptDto? Attempt);

/// <summary>The person's newest purchase of this plan for themselves: the terms they agreed to, never the plan's of today. One whose card was refused, or whose payment expired, is not told.</summary>
public sealed record PlanAttemptDto(
    MembershipPurchaseDto Purchase,
    // A payment by card was begun and is not finished: it is continued, never started anew.
    bool CardBegun,
    // Of the membership the purchase gave, while it is active.
    DateTimeOffset? ValidUntilUtc);
