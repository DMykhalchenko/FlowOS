// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Commands;

// #8697 — the ledger half of a GDPR erasure, beside EraseStoredPaymentTokensCommand (data-retention.md →
// Payments ruling). The token handler stops the card being charged; this one stops the books naming the
// person. Every order and settlement row of the client is anonymised IN PLACE — amounts, statuses and
// timestamps stay, because they are the studio's accounting.
public sealed record ErasePaymentRecordsForClientCommand(TenantId TenantId, PaymentClientId ClientId);

public sealed record ErasePaymentRecordsResult(int OrdersErased, int PaymentsErased);

public sealed class ErasePaymentRecordsForClientHandler
{
    private readonly IOrderRepository _orders;
    private readonly IPaymentRepository _payments;
    private readonly TimeProvider _clock;

    public ErasePaymentRecordsForClientHandler(IOrderRepository orders, IPaymentRepository payments, TimeProvider clock)
    {
        _orders = orders;
        _payments = payments;
        _clock = clock;
    }

    // Returns how many rows changed, so a repeat reports zero and an erasure receipt can state the number.
    public async Task<ErasePaymentRecordsResult> HandleAsync(ErasePaymentRecordsForClientCommand command, CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow();

        // GetByClientAsync is platform-wide by design (an account merge has no tenant in context), and a
        // PlatformActor-kind client has rows in every studio they ever paid in. A studio's erasure request
        // reaches that studio's rows only — the tenant filter is what keeps it from rewriting another
        // studio's books.
        var orders = (await _orders.GetByClientAsync(command.ClientId, cancellationToken).ConfigureAwait(false))
            .Where(o => o.TenantId == command.TenantId);
        var payments = (await _payments.GetByClientAsync(command.ClientId, cancellationToken).ConfigureAwait(false))
            .Where(p => p.TenantId == command.TenantId);

        var ordersErased = orders.Count(o => o.Erase(now));
        var paymentsErased = payments.Count(p => p.Erase(now));

        if (ordersErased > 0)
            await _orders.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        if (paymentsErased > 0)
            await _payments.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return new ErasePaymentRecordsResult(ordersErased, paymentsErased);
    }
}
