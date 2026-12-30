// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Commands;

// SurvivorPayer is the id the survivor is billed under (IPaymentPayerResolver): its linked account when it has one, the client id otherwise (#12079).
public sealed record RepointPaymentRecordsOnClientsMergedCommand(TenantId TenantId, Guid SurvivorClientId, Guid RetiredClientId, PaymentClientId SurvivorPayer);

public sealed record RepointPaymentRecordsOnClientsMergedResult(int Orders, int Payments, int StoredMethods);

// #7486 / DEC-277 item 5 — this module's step of the host's merge of two CRM clients, beside RepointPaymentRecordsOnMergeHandler (the operator's
// ACCOUNT merge, a different identity space). Every order, settlement row and card on file billed under the retired client moves onto the
// survivor; only the payer reference changes, so the studio's ledger keeps every amount and status. Re-runnable: it reads the retired client's rows fresh.
// The books are cut to this tenant — GetByClientAsync is platform-wide, and a CRM client id belongs to one studio only by the id's own uniqueness, which
// is the wrong thing to rest a rewrite of someone's ledger on.
//
// #12079 — the rows land under the survivor's payer id, not its client id: a survivor linked to an account is read under that account, and a row
// moved onto its client id would drop out of its ledger and its erasure. The card check looks at both ids the survivor can hold a card under.
//
// A card the survivor already holds (same provider, same token hash, both active) cannot be moved as active — the filtered unique index would refuse
// it, and two copies of one card help nobody — so the retired copy is revoked first and its row moves as an audit record.
public sealed class RepointPaymentRecordsOnClientsMergedHandler
{
    private readonly IOrderRepository _orders;
    private readonly IPaymentRepository _payments;
    private readonly IStoredPaymentMethodRepository _methods;
    private readonly IDiscountCouponRepository _coupons;
    private readonly TimeProvider _clock;

    public RepointPaymentRecordsOnClientsMergedHandler(
        IOrderRepository orders, IPaymentRepository payments, IStoredPaymentMethodRepository methods, IDiscountCouponRepository coupons, TimeProvider clock)
    {
        _orders = orders;
        _payments = payments;
        _methods = methods;
        _coupons = coupons;
        _clock = clock;
    }

    public async Task<RepointPaymentRecordsOnClientsMergedResult> HandleAsync(RepointPaymentRecordsOnClientsMergedCommand command, CancellationToken cancellationToken)
    {
        var retired = PaymentClientId.ForCrmClient(command.RetiredClientId);
        var survivor = command.SurvivorPayer;
        var now = _clock.GetUtcNow();

        var orders = (await _orders.GetByClientAsync(retired, cancellationToken).ConfigureAwait(false))
            .Where(o => o.TenantId == command.TenantId).ToList();
        foreach (var order in orders)
            order.RepointClientOnMerge(survivor, now);
        if (orders.Count > 0)
            await _orders.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        var payments = (await _payments.GetByClientAsync(retired, cancellationToken).ConfigureAwait(false))
            .Where(p => p.TenantId == command.TenantId).ToList();
        foreach (var payment in payments)
            payment.RepointClientOnMerge(survivor, now);
        if (payments.Count > 0)
            await _payments.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        var methods = await _methods.GetByClientAsync(command.TenantId, retired, cancellationToken).ConfigureAwait(false);
        if (methods.Count > 0)
        {
            var held = (await _methods.GetByClientAsync(command.TenantId, survivor, cancellationToken).ConfigureAwait(false)).ToList();
            var survivorClient = PaymentClientId.ForCrmClient(command.SurvivorClientId);
            if (survivorClient != survivor)
                held.AddRange(await _methods.GetByClientAsync(command.TenantId, survivorClient, cancellationToken).ConfigureAwait(false));
            foreach (var method in methods)
            {
                if (method.Status == StoredPaymentMethodStatus.Active
                    && held.Any(h => h.Status == StoredPaymentMethodStatus.Active && h.Provider == method.Provider && h.TokenHash == method.TokenHash))
                    method.Revoke(now);
                method.RepointClientOnMerge(survivor, now);
            }

            await _methods.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        // #8074 — coupons are held by the client, not by the payer, so they move onto the surviving client's id.
        var coupons = await _coupons.GetByClientAsync(command.TenantId, command.RetiredClientId, cancellationToken).ConfigureAwait(false);
        foreach (var coupon in coupons)
            coupon.MoveToClient(command.SurvivorClientId);
        if (coupons.Count > 0)
            await _coupons.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return new RepointPaymentRecordsOnClientsMergedResult(orders.Count, payments.Count, methods.Count);
    }
}
