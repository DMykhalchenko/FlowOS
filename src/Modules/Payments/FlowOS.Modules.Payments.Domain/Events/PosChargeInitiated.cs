// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Domain.Events;

// #2872/#6407 — the host handed the in-person charge to a terminal app (any rail); the operation handle is
// recorded on the Payment and the tap is now in flight. The handle itself is not carried on the event.
public sealed record PosChargeInitiated(
    TenantId TenantId, PaymentId PaymentId, string OrderId, DateTimeOffset OccurredAt);
