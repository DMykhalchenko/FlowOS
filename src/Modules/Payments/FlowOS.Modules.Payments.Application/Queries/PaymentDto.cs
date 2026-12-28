// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Application.Commands;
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
    string Kind,
    // #6317 — the rail that took the money, for PaymentDetail's «Спосіб» row on a payment settled without a
    // host present (online/POS carry no AcceptedMethod). Trailing + defaulted so positional callers that
    // do not know it are unchanged.
    string? Provider = null,
    // #6743 — the studio the payment belongs to. A payee-scoped read (a teacher's «Оплати») spans every studio they
    // hotel at, so the feed needs it to say whose payment a row is; a tenant-scoped read already knows it.
    Guid? TenantId = null,
    // #11682 — what went back on this charge already (the recorded returns against it), read only for a row that is owed back: PaymentDto carried none, so a payment partly returned
    // earlier showed its whole amount as the sum to return. Zero for every other row.
    long ReturnedKopecks = 0,
    // #12415 — on a refund attempt: the bank's figure when it is not the asked one (null otherwise), and what would still be owed after recording it.
    long? ReportedRefundKopecks = null,
    long LeftAfterReportedKopecks = 0,
    // #12415 — on a refund attempt: the bank said «success» and named no sum in UAH, so the host cannot record it as made.
    bool RefundAmountUnknown = false,
    // #8702 — on a row owed back: how much of it is owed (the difference of a cheaper class, or all the provider took); null = the whole amount.
    long? RefundDueKopecks = null)
{
    // The sum a screen shows for the row: for a payment owed back, what is still to go back; for every other row, its own amount.
    public long FigureKopecks => string.Equals(Status, nameof(PaymentStatus.RefundOwed), StringComparison.OrdinalIgnoreCase)
        ? Math.Max(0, (RefundDueKopecks ?? AmountKopecks) - ReturnedKopecks)
        : AmountKopecks;

    public static PaymentDto From(Payment p) => WithReturned(p, 0L);

    public static PaymentDto WithReturned(Payment p, long returnedKopecks) => new(
        p.Id.Value, p.ProviderOrderRef, p.ClientId.Value, p.AmountKopecks,
        p.Description, p.Status.ToString(), p.CreatedAt,
        p.CompletedAt, p.FailedAt, p.FailureCode,
        p.ClientDisplayName, p.AcceptedAt, p.AcceptedMethod,
        p.RefundedAt, p.RefundReason, p.RefundOwedAt,
        p.Kind.ToString(), p.Provider?.ToString(), p.TenantId.Value, returnedKopecks, p.ReportedRefundKopecks,
        RefundAmountUnknown: p.RefundAmountUnknown, RefundDueKopecks: p.RefundDueKopecks);

    // A payment owed back is read with the returns recorded against it (RefundLedger, the sum every refund path uses); any other row needs no read.
    public static async Task<PaymentDto> FromAsync(Payment p, IPaymentRepository payments, CancellationToken cancellationToken)
    {
        if (p.Status is not PaymentStatus.RefundOwed)
            return From(p);

        var siblings = await payments.GetByOrderAsync(p.OrderId, p.TenantId, cancellationToken).ConfigureAwait(false);
        return WithReturned(p, RefundLedger.AlreadyRefunded(p, siblings));
    }
}
