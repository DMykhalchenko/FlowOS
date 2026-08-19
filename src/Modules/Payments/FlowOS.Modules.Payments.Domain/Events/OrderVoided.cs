// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Domain.Events;

// #3684 — the order no longer names an obligation. Raised only when nothing was ever collected against
// it; an order with a Completed/Accepted settlement is not voided (that money is owed BACK, a different
// fact PaymentRefundOwedOnBookingCancellationHandler already records on the Payment side).
public sealed record OrderVoided(
    TenantId TenantId, OrderId OrderId, string Reason, DateTimeOffset OccurredAt);
