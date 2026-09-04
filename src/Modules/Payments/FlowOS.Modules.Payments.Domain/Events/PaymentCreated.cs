// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Domain.Events;

// Provider is nullable with Payment.Provider's meaning: null is a rail that never reached a provider
// (Cash/Comp/WriteOff), not an unknown one. Carried because Payment.Create is the ONE factory every
// rail goes through — monobank invoice, POS charge, LiqPay checkout, comp, offline and reschedule
// credit — so the event type alone cannot say which one raised it (#5065).
//
// Kind is carried for the same reason and is the other half of that fact (#5077): Payment.CreateRefundAttempt
// opens its refund row through this same event, so without it a refund attempt is indistinguishable
// from a checkout and lands in the funnel's Created bucket beside real attempts to take money.
public sealed record PaymentCreated(
    TenantId TenantId, PaymentId PaymentId, string OrderId,
    PaymentClientId ClientId, long AmountKopecks, string Description,
    DateTimeOffset OccurredAt, PaymentProvider? Provider, SettlementKind Kind);
