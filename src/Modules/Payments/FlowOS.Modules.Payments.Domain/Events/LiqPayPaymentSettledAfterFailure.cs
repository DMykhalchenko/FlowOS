// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Domain.Events;

// #5886 — the LiqPay mirror of MonobankPaymentSettledAfterFailure (#5060): a `success` callback arrived
// AFTER the payment was already marked Failed (and its consumers — seat release, membership-purchase
// cancellation — had already acted on that Failed callback). LiqPay carries no invoice concept distinct
// from ProviderOrderRef, so unlike its Monobank sibling this carries no separate invoice id. Distinct from
// PaymentCompleted so the funnel does not read this as an ordinary success, and distinct from
// PaymentRefundOwed so an auditor can see the payment came from a Failed row rather than a Completed one
// discovered to be unwanted.
public sealed record LiqPayPaymentSettledAfterFailure(
    TenantId TenantId, PaymentId PaymentId, string OrderId,
    string SupersededFailureCode, DateTimeOffset OccurredAt);
