// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Domain.Events;

// Payload deliberately excludes the masked display itself — no unnecessary internal aggregate state
// leakage; a subscriber that needs the new value reads it back via the query, not the event.
public sealed record PayoutDestinationUpdated(
    TenantId TenantId, PaymentProviderConnectionId PaymentProviderConnectionId,
    PaymentProvider Provider, DateTimeOffset OccurredAt);
