// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Monetary;

namespace FlowOS.Modules.Platform.Domain.Subscriptions;

// DEC-093 (supersedes DEC-088, docs/domain/decision-log.md): there is ONE paid tier (Pro), priced by
// BillingPeriod — not three plans. The same table drives both the initial purchase capture
// (StartSubscriptionPurchaseHandler) and every renewal charge (InitiateSubscriptionChargeHandler), so a
// six-month purchase renews at the six-month price, never falling back to a flat monthly amount (#4531).
//
// #4537 (owner decision 2026-08-27): a Studio subject (SubscriptionSubjectKind.Studio) pays a higher rate
// than a solo Practitioner — 1500/8100/15000 UAH, a flat 3x scale of the practitioner table. Both call
// sites already shared this one table before this change; they were only missing the subject-kind axis,
// so widening the key here — rather than adding a second table — is what keeps renewal and initial capture
// unable to disagree.
public static class SubscriptionPlanPricing
{
    public static Money PriceFor(SubscriptionSubjectKind subjectKind, BillingPeriod period) => (subjectKind, period) switch
    {
        (SubscriptionSubjectKind.Practitioner, BillingPeriod.Month) => Money.FromUah(500),
        (SubscriptionSubjectKind.Practitioner, BillingPeriod.SixMonth) => Money.FromUah(2700),
        (SubscriptionSubjectKind.Practitioner, BillingPeriod.Year) => Money.FromUah(5000),
        (SubscriptionSubjectKind.Studio, BillingPeriod.Month) => Money.FromUah(1500),
        (SubscriptionSubjectKind.Studio, BillingPeriod.SixMonth) => Money.FromUah(8100),
        (SubscriptionSubjectKind.Studio, BillingPeriod.Year) => Money.FromUah(15000),
        _ => throw new InvalidOperationException($"platform.subscription.unmapped_period_price:{subjectKind}:{period}"),
    };
}
