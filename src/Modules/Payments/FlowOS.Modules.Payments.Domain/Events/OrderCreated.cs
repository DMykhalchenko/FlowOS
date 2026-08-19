// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Domain.Events;

public sealed record OrderCreated(
    TenantId TenantId, OrderId OrderId, PaymentClientId ClientId,
    string SubjectRef, long AmountDueKopecks, string Description,
    DateTimeOffset OccurredAt);
