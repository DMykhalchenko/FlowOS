// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Domain.Events;

// #6425 — the host handed a Refund-kind attempt to a terminal app (monobank Tap-to-Phone's
// paymentType=refund deeplink); the operation handle is recorded on the attempt row and the tap is now in
// flight. Distinct from PosChargeInitiated: money is moving OUT on this row, not in, and a feed/report
// reading the charge-directional event on a Refund row would misreport the direction.
public sealed record PosRefundInitiated(
    TenantId TenantId, PaymentId PaymentId, string OrderId, DateTimeOffset OccurredAt);
