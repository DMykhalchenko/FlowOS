// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Domain.Events;

// #5060 — a Monobank invoice's terminal `success` callback arrived AFTER the payment was already marked
// Failed (and its consumers — seat release, membership-purchase cancellation — had already acted on that
// Failed callback). The money is real; the seat/membership slot it funded may already be gone. Distinct
// from MonobankPaymentCompleted so the funnel does not read this as an ordinary success, and distinct from
// PaymentRefundOwed so an auditor can see the payment came from a Failed row rather than a Completed one
// discovered to be unwanted.
public sealed record MonobankPaymentSettledAfterFailure(
    TenantId TenantId, PaymentId PaymentId, string OrderId,
    MonobankInvoiceId InvoiceId, string SupersededFailureCode, DateTimeOffset OccurredAt);
