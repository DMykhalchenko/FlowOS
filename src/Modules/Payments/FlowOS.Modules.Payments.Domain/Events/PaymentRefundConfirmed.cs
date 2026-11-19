// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Domain.Events;

// DEC-069-A (#3419) — the provider confirmed a refund attempt succeeded. It may be only PART of the charge,
// so it does not close the charge's RefundOwed action item: PaymentRefunded, raised when the ledger shows
// nothing left, does (#10905 H1).
public sealed record PaymentRefundConfirmed(
    TenantId TenantId, PaymentId PaymentId, string OrderId, PaymentId RefundOfPaymentId, DateTimeOffset OccurredAt);
