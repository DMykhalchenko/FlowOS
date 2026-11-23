// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Domain.Events;

// D52-X17 / #11261 — the host kept a payment that arrived after a refusal (RefundOwed, LateSettlementAfterFailure) and chose «Зарахувати» instead of «Повернути»: the row is Completed now. Not a MonobankPaymentCompleted:
// the money was settled when it arrived and nothing is settled again, so none of the consumers of a first-time settlement (the order's grant, the host's alert, the funnel) may run for it. The one thing that follows is the
// close of the RefundOwed item in «Потребує дії».
public sealed record LateSettlementCredited(TenantId TenantId, PaymentId PaymentId, string OrderId, DateTimeOffset OccurredAt);
