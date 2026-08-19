// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Domain.Events;

public sealed record MonobankPaymentCompleted(
    TenantId TenantId, PaymentId PaymentId, string OrderId,
    MonobankInvoiceId InvoiceId, DateTimeOffset OccurredAt);
