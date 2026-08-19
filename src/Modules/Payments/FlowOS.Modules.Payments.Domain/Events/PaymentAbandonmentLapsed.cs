// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Domain.Events;

// #3832 / owner ruling on #3845 — a REFUSED attempt's grace window ran out with nothing settling its
// order. Raised by Payment.LapseAfterFailure, and distinct from PaymentExpired on purpose: the payment row
// is still Failed (the host must keep seeing "declined", not "expired"), so this says only that the attempt
// has stopped being worth waiting on. What a subscriber does about the thing the money was FOR — release a
// seat, cancel a purchase — is that subscriber's business, not this module's.
public sealed record PaymentAbandonmentLapsed(
    TenantId TenantId, PaymentId PaymentId, string OrderId, DateTimeOffset OccurredAt);
