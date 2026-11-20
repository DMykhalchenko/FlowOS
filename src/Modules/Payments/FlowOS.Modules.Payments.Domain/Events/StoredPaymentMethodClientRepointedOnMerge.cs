// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Domain.Events;

// #7486 / DEC-277 item 5 — this module's step of the host's merge of two clients: a card on file of the retired client now belongs to
// the survivor. Ids only; like every event of this aggregate it carries no token.
public sealed record StoredPaymentMethodClientRepointedOnMerge(
    TenantId TenantId,
    StoredPaymentMethodId MethodId,
    PaymentClientId PreviousClientId,
    PaymentClientId NewClientId,
    DateTimeOffset OccurredAt);
