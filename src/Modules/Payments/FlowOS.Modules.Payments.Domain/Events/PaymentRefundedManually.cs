// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Domain.Events;

// DEC-069-A (#3419) ruling #5 — a host attested this refund happened out of band; no provider call was
// made. Distinct from PaymentRefundConfirmed so downstream reporting never conflates the two.
public sealed record PaymentRefundedManually(
    TenantId TenantId, PaymentId PaymentId, string OrderId, string Reason, string ActorId,
    string ProviderTransactionReference, DateTimeOffset OccurredAt);
