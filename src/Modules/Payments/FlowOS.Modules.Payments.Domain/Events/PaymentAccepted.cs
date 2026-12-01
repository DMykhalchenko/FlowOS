// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Domain.Events;

// Provider is nullable with Payment.Provider's meaning: null is a rail that never reached a provider
// (Cash/Comp/WriteOff), not an unknown one. Carried because Payment.Accept is provider-agnostic —
// RecordOfflinePaymentCommand, RecordCompCommand and RepointOrderSubjectCommand all reach it (#5065).
public sealed record PaymentAccepted(
    TenantId TenantId, PaymentId PaymentId, string OrderId, string Method, DateTimeOffset OccurredAt,
    PaymentProvider? Provider,
    // D52-X39b (#11551) — appended: the person who confirmed the money by hand; null when no person is named (a system settlement, or a row from before this).
    PlatformActorId? ConfirmedBy = null);
