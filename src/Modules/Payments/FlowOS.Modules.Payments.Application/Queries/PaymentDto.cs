// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Domain.Aggregates;

namespace FlowOS.Modules.Payments.Application.Queries;

// #5098 — Kind carries the settlement's OWN kind (Payment.Kind, SettlementKind — Charge/Refund/etc.), never
// to be confused with Status: a Refund-kind row can be Completed, and reading Status alone cannot tell a
// caller apart a completed CHARGE from a completed REFUND, which is exactly the defect this field closes.
public sealed record PaymentDto(
    Guid Id, string OrderId, Guid ClientId, long AmountKopecks,
    string Description, string Status, DateTimeOffset CreatedAt,
    DateTimeOffset? CompletedAt, DateTimeOffset? FailedAt, string? FailureCode,
    string? ClientDisplayName, DateTimeOffset? AcceptedAt, string? AcceptedMethod,
    DateTimeOffset? RefundedAt, string? RefundReason, DateTimeOffset? RefundOwedAt,
    string Kind)
{
    public static PaymentDto From(Payment p) => new(
        p.Id.Value, p.ProviderOrderRef, p.ClientId.Value, p.AmountKopecks,
        p.Description, p.Status.ToString(), p.CreatedAt,
        p.CompletedAt, p.FailedAt, p.FailureCode,
        p.ClientDisplayName, p.AcceptedAt, p.AcceptedMethod,
        p.RefundedAt, p.RefundReason, p.RefundOwedAt,
        p.Kind.ToString());
}
