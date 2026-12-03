// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Web.Payments;

public sealed record PaymentErasureResult(int TokensErased, int OrdersErased, int PaymentsErased);

// #12067 — erases a CRM client's card tokens and ledger rows under EVERY id they can have been written under, not only the one the
// resolver bills today. A linked client is billed under the actor (PaymentPayerResolver), but the host's own write paths (a payment
// recorded at the desk, a comp, a pay link, an extension) bill ForCrmClient whatever the link, and a client merge moves rows to the
// survivor's CRM-kind id: erasing under the actor alone left those rows naming the person and their cards able to charge, while the
// erasure answered done. The tokens go before the ledger, for the reason GdprEndpoints gives.
public static class PaymentRecordsEraser
{
    public static async Task<PaymentErasureResult> EraseAsync(
        TenantId tenantId,
        PaymentClientId resolvedPayer,
        Guid crmClientId,
        EraseStoredPaymentTokensHandler paymentTokens,
        ErasePaymentRecordsForClientHandler paymentRecords,
        CancellationToken cancellationToken)
    {
        var crmPayer = PaymentClientId.ForCrmClient(crmClientId);
        PaymentClientId[] payers = resolvedPayer == crmPayer ? [crmPayer] : [resolvedPayer, crmPayer];

        var tokens = 0;
        var orders = 0;
        var payments = 0;
        foreach (var payer in payers)
            tokens += await paymentTokens.HandleAsync(new EraseStoredPaymentTokensCommand(tenantId, payer), cancellationToken).ConfigureAwait(false);

        foreach (var payer in payers)
        {
            var records = await paymentRecords.HandleAsync(new ErasePaymentRecordsForClientCommand(tenantId, payer), cancellationToken).ConfigureAwait(false);
            orders += records.OrdersErased;
            payments += records.PaymentsErased;
        }

        return new PaymentErasureResult(tokens, orders, payments);
    }
}
