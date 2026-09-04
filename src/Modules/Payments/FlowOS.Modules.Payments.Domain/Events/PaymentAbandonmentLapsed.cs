// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Domain.Events;

// #3832 / owner ruling on #3845 — a REFUSED attempt's grace window ran out with nothing settling its
// order. Raised by Payment.LapseAfterFailure, and distinct from PaymentExpired on purpose: the payment row
// is still Failed (the host must keep seeing "declined", not "expired"), so this says only that the attempt
// has stopped being worth waiting on. What a subscriber does about the thing the money was FOR — release a
// seat, cancel a purchase — is that subscriber's business, not this module's.
//
// Provider carries Payment.Provider's meaning — null is a rail that never reached a provider, not an
// unknown one. It is here for the same reason PaymentExpired has it (#5065): every rail can reach this
// event. A refusal is set by MarkFailed (LiqPay), MarkFailedByMonobank and MarkPosChargeFailed alike,
// and GetLapsedFailuresAsync sweeps on Status/FailedAt with no Provider filter, so the type name cannot
// say which rail lapsed — leaving monobank and POS abandonment reading as zero in the funnel.
public sealed record PaymentAbandonmentLapsed(
    TenantId TenantId, PaymentId PaymentId, string OrderId, DateTimeOffset OccurredAt,
    PaymentProvider? Provider);
