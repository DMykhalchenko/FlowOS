// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Domain.Events;

// #6093, DEC-137 §4/§6 — this module's step of the orchestrated account merge: a settlement row's
// PaymentClientId is re-pointed onto the survivor. Amount, status and every other settlement fact are
// untouched — only the payer reference moves.
public sealed record PaymentClientRepointedOnMerge(
    TenantId TenantId,
    PaymentId PaymentId,
    PaymentClientId PreviousClientId,
    PaymentClientId NewClientId,
    DateTimeOffset OccurredAt);
