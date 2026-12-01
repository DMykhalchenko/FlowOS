// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Domain.Events;

// #10937 layer 7 — a refund attempt the provider could not confirm for as long as the studio configured (LiqPay answers «unknown» to most), so the sweep stops asking and the host
// decides. Raised on the Refund-kind row itself; the original charge row stays RefundOwed.
public sealed record PaymentRefundUnconfirmed(
    TenantId TenantId, PaymentId PaymentId, string OrderId, PaymentId RefundOfPaymentId, DateTimeOffset OccurredAt);
