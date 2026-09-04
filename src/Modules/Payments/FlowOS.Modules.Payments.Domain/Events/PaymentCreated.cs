// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Domain.Events;

// Provider is nullable with Payment.Provider's meaning: null is a rail that never reached a provider
// (Cash/Comp/WriteOff), not an unknown one. Carried because Payment.Create is the ONE factory every
// rail goes through — monobank invoice, POS charge, LiqPay checkout, comp, offline and reschedule
// credit — so the event type alone cannot say which one raised it (#5065).
public sealed record PaymentCreated(
    TenantId TenantId, PaymentId PaymentId, string OrderId,
    PaymentClientId ClientId, long AmountKopecks, string Description,
    DateTimeOffset OccurredAt, PaymentProvider? Provider);
