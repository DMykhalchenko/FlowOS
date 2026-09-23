// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Domain.Events;

// #6093, DEC-137 §4/§6 — this module's step of the orchestrated account merge: an order's
// PaymentClientId is re-pointed onto the survivor. Amount, description and the subject trail are
// untouched — only the payer reference moves.
public sealed record OrderClientRepointedOnMerge(
    TenantId TenantId,
    OrderId OrderId,
    PaymentClientId PreviousClientId,
    PaymentClientId NewClientId,
    DateTimeOffset OccurredAt);
