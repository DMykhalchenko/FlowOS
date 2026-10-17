// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Domain.Events;

// #7329 (A7) — the host asked for ONE reminder to the payer of an order that is still owed. This says only that; it does not send
// anything and moves no money. The Notifications handler (Web) turns it into the message to the payer, resolving who that is from
// ClientId, and SubjectRef names what is owed ("booking-<guid>" for a booking — Payments reads it as an opaque string).
// OutstandingKopecks is what is still owed at the moment of the request, for the message's amount; RequestedBy is the host, for audit.
public sealed record PaymentReminderRequested(
    TenantId TenantId,
    OrderId OrderId,
    PaymentClientId ClientId,
    string SubjectRef,
    long OutstandingKopecks,
    PlatformActorId RequestedBy,
    DateTimeOffset OccurredAt);
