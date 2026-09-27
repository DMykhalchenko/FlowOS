// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Domain.Events;

// #2872/#6407 — the bank confirmed the in-person charge (any terminal rail). Only now may the order be fulfilled.
public sealed record PosChargeCompleted(
    TenantId TenantId, PaymentId PaymentId, string OrderId, DateTimeOffset OccurredAt);
