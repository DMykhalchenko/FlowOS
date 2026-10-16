// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Domain.Events;

// #7323 — PayByUtc is the moment after which the obligation no longer buys what it was for (see
// OrderPayBy); null when the order has no deadline (policy Off/Optional, a free or covered booking, or a
// class that has already started). It is carried on the event rather than stored on the order: the consumer
// that shows «Оплатіть до …» (the «Оплатити» ActionItem, D14-P1) needs it exactly once, at the moment the
// obligation arises. SubjectRef resolves the booking (BookingPaymentOrderId.TryParseBookingId) and through
// it the slot — Payments names neither, by design (#1904). Optional and trailing so an event already in the
// outbox still deserializes.
public sealed record OrderCreated(
    TenantId TenantId, OrderId OrderId, PaymentClientId ClientId,
    string SubjectRef, long AmountDueKopecks, string Description,
    DateTimeOffset OccurredAt, DateTimeOffset? PayByUtc = null);
