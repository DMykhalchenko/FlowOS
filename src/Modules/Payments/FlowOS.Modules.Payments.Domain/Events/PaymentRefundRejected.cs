// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Domain.Events;

// DEC-069-A (#3419) — the provider explicitly rejected a refund attempt (never for an ambiguous/timeout
// outcome — ruling #6 keeps that attempt Pending instead).
public sealed record PaymentRefundRejected(
    TenantId TenantId, PaymentId PaymentId, string OrderId, PaymentId RefundOfPaymentId, string FailureCode,
    DateTimeOffset OccurredAt);
