// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Domain.Events;

// #8697, data-retention.md → Payments ruling — the settlement row was anonymised in place under an
// erasure request. Like OrderClientErased it names nobody; amount and status are on the row, not here.
public sealed record PaymentClientErased(
    TenantId TenantId,
    PaymentId PaymentId,
    DateTimeOffset OccurredAt);
