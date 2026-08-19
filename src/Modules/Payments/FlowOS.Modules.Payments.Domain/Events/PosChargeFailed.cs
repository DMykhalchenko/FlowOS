// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Domain.Events;

// #2872 — check.php reported the in-person charge did not succeed (declined / cancelled at the terminal).
public sealed record PosChargeFailed(
    TenantId TenantId, PaymentId PaymentId, string OrderId, string FailureCode, DateTimeOffset OccurredAt);
