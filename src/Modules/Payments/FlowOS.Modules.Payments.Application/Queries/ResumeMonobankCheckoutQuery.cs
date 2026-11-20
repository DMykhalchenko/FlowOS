// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Orders;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Queries;

/// <summary>
/// #5582 follow-up — the monobank counterpart to <see cref="ResumeLiqPayCheckoutHandler"/>. Hands a payer
/// BACK the checkout they already have, re-derived from nothing at all: the attempt's own
/// <see cref="Payment.MonobankPageUrl"/>, carried on the row since <c>AttachMonobankInvoice</c>.
/// </summary>
/// <remarks>
/// <para>
/// A purely LOCAL read, unlike the LiqPay resume, which re-signs a payload — there is nothing to
/// re-derive here, because monobank's hosted page is a URL it minted once at creation and never a
/// payload FlowOS can reconstruct. Handing back the SAME url is also the only thing that is safe: two
/// live monobank invoices open for one booking at once is the double-charge #5582's own report warned
/// about, and a fresh invoice must never be minted while this one may still be paid.
/// </para>
/// <para>
/// This does not ask monobank anything — it cannot, by construction, tell "still genuinely live" apart
/// from "abandoned but not yet past its validity window nor reconciled". That distinction is
/// <see cref="Commands.ReconcileMonobankInvoicesHandler.ReconcileNowAsync"/>'s job, which the caller
/// falls back to only when there is nothing here to resume (no stored url — a row from before this
/// column existed — or the attempt is not Pending).
/// </para>
/// </remarks>
public sealed record ResumeMonobankCheckoutQuery(TenantId TenantId, string OrderId);

public sealed record MonobankResumeResult(Guid PaymentId, string PageUrl);

public sealed class ResumeMonobankCheckoutHandler
{
    private readonly IPaymentRepository _payments;
    private readonly IOrderRepository _orders;
    private readonly TimeProvider _time;

    public ResumeMonobankCheckoutHandler(IPaymentRepository payments, IOrderRepository orders, TimeProvider? time = null)
    {
        _payments = payments;
        _orders = orders;
        _time = time ?? TimeProvider.System;
    }

    /// <returns>
    /// The still-live checkout's own payment id and page url, or <c>null</c> when there is nothing to
    /// resume — no order, no Pending monobank attempt under this reference, a debt already settled, or a
    /// Pending attempt with no stored url (a row written before this column existed; the caller's fallback
    /// handles that case).
    /// </returns>
    public async Task<MonobankResumeResult?> HandleAsync(ResumeMonobankCheckoutQuery query, CancellationToken cancellationToken)
    {
        var order = await _orders.FindBySubjectRefAsync(query.TenantId, query.OrderId, cancellationToken).ConfigureAwait(false);
        if (order is null)
            return null;

        var settlements = await _payments.GetByOrderAsync(order.Id, query.TenantId, cancellationToken).ConfigureAwait(false);

        // Mirrors ResumeLiqPayCheckoutHandler/GenerateLiqPayCheckoutHandler: the debt, not the row, decides
        // whether there is anything left to resume — a rescheduled booking's order carries settlements
        // keyed to the booking it replaced (#3443).
        if (order.IsSettled(settlements.Select(SettlementLine.From)))
            return null;

        var attempt = settlements.LastOrDefault(p => LiqPayAttemptReference.BelongsTo(p.ProviderOrderRef, query.OrderId));

        // #10937 B5 — a Pending attempt, or a FAILED one whose invoice still accepts a payment (a declined card is retried on the same hosted page): the same page is handed back and no second invoice is minted.
        return attempt is { Provider: PaymentProvider.Monobank, MonobankPageUrl.Length: > 0 }
               && (attempt.Status is PaymentStatus.Pending || attempt.IsMonobankInvoiceStillPayable(_time.GetUtcNow()))
            ? new MonobankResumeResult(attempt.Id.Value, attempt.MonobankPageUrl!)
            : null;
    }
}
