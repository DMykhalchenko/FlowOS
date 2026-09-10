// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Domain.Events;

// #3988 — an order's window ran out with NO settlement row ever created against it. Raised by
// Order.LapseWithoutAttempt.
//
// Distinct from PaymentAbandonmentLapsed, and the distinction is the reason this event exists: that one
// says a payment that HAPPENED has stopped being worth waiting on, so it names a PaymentId. Here no
// payment ever existed — the checkout was refused before the row was created — so there is nothing to name
// but the order and what it stands for. Every net in this module keys on a Payment row's transition, which
// is exactly why this case escaped all of them.
//
// SubjectRef, not the whole subject list: a subscriber asks "is this one mine?", and the answer is about
// what the order stands for NOW (Order.CurrentSubjectRef). Payments does not interpret it — the string is
// opaque here and stays that way (ADR-0004). What to DO about an obligation that was never attempted is
// the subscriber's business: a membership purchase without money is nothing and gets cancelled, a
// booking's held seat is settleable at the desk and is left alone — unless the studio made online prepay
// Required, which is #5566's subscriber and its whole judgement to make, not this module's.
public sealed record OrderAbandonedWithoutAttempt(
    TenantId TenantId, OrderId OrderId, string SubjectRef, DateTimeOffset OccurredAt);
