// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Domain.Events;

// Provider is nullable and carries the same meaning as Payment.Provider: null means this row never
// touched a real-money provider (Cash/Comp/WriteOff), not "unknown". It is on the event because
// Payment.Expire is raised for EVERY rail — the expiry sweep filters on Status and CreatedAt only,
// and MonobankInvoiceStatus expires a monobank row by hand — so nothing downstream can recover the
// provider from the event TYPE the way it can for MonobankPaymentX / PosChargeX (#5065).
//
// Kind is here for the same reason and completes the pair (#5081): the expiry sweep
// (GetStalePendingAsync) filters on Status and CreatedAt with no Kind filter either, so it reaps a
// stuck REFUND ATTEMPT — which is Pending like any checkout — and the resulting expiry was counted as
// a checkout abandonment on the rail the refund was reversing.
public sealed record PaymentExpired(
    TenantId TenantId, PaymentId PaymentId, string OrderId, DateTimeOffset OccurredAt,
    PaymentProvider? Provider, SettlementKind Kind);
