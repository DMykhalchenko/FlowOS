// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Domain.Events;

// DEC-069-A (#3419) — the provider confirmed a refund attempt succeeded.
public sealed record PaymentRefundConfirmed(
    TenantId TenantId, PaymentId PaymentId, string OrderId, PaymentId RefundOfPaymentId, DateTimeOffset OccurredAt);
