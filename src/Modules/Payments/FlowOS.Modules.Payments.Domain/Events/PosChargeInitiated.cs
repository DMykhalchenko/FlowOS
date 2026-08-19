// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Domain.Events;

// #2872 — the host handed the in-person charge to the PrivatBank «Термінал» app; the operation token is
// recorded on the Payment and the tap is now in flight. The token itself is not carried on the event.
public sealed record PosChargeInitiated(
    TenantId TenantId, PaymentId PaymentId, string OrderId, DateTimeOffset OccurredAt);
