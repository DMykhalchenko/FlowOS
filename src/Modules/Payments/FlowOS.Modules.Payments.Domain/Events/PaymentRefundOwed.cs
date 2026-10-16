// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Domain.Events;

// D24-A0-4 — PayerActorId is the person who paid, when the payment knows them as a platform actor; null when the payer is
// only a CRM client of the studio (the payment holds the client's id, and Payments cannot turn a client into a person).
// A new field, optional, with a default: events are stored as JSON in the outbox, and a row written before this field
// existed has none — a required one would fail to deserialise a message still waiting for its handler.
public sealed record PaymentRefundOwed(
    TenantId TenantId, PaymentId PaymentId, string OrderId, string Reason, DateTimeOffset OccurredAt,
    PlatformActorId? PayerActorId = null);
