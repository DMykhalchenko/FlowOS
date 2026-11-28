// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Payments;

namespace FlowOS.Web.Notifications.ActionItems;

// #11704 (owner 28.11, D52-X47) — a «Потребує дії» row of a SPACE about money whose payee is a practitioner is removed, open or closed: the space may not act on it (INV-PAY-040) and the payer and the sum
// are not its to read, in its list of closed actions either. Since #11710 none is opened; this takes away the ones opened before. Removed, not closed: a closed row stays in the list and would say that
// somebody did what nobody did. Only an order found with a practitioner payee removes a row — one that cannot be found keeps it. A person's own item is never touched.
public sealed class PractitionerMoneySpaceItemSweeper
{
    private static readonly ActionItemType[] MoneyTypes =
        [ActionItemType.PaymentAwaiting, ActionItemType.RefundOwed, ActionItemType.OverSettled, ActionItemType.MergeDoublePaid];

    private readonly IActionItemRepository _items;
    private readonly IPaymentRepository _payments;
    private readonly IOrderRepository _orders;
    private readonly ILogger<PractitionerMoneySpaceItemSweeper> _logger;

    public PractitionerMoneySpaceItemSweeper(
        IActionItemRepository items, IPaymentRepository payments, IOrderRepository orders, ILogger<PractitionerMoneySpaceItemSweeper> logger)
    {
        _items = items;
        _payments = payments;
        _orders = orders;
        _logger = logger;
    }

    // Returns how many rows were removed.
    public async Task<int> SweepAsync(CancellationToken cancellationToken)
    {
        var removed = 0;
        foreach (var item in await _items.GetForSpacesAsync(MoneyTypes, cancellationToken).ConfigureAwait(false))
        {
            // One row's failure must not starve the ones behind it: it stays a candidate every sweep.
            try
            {
                if (item.TenantId is not { } space || !await IsPractitionersAsync(space, item, cancellationToken).ConfigureAwait(false))
                    continue;

                await _items.RemoveAsync(item, cancellationToken).ConfigureAwait(false);
                removed++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "PractitionerMoneySpaceItems: item {ItemId} skipped this sweep.", item.Id);
            }
        }

        if (removed > 0)
            await _items.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return removed;
    }

    // The subject says how to reach the order: a booking by its subject ref, a payment by itself, an order directly. A row of any other subject is not read as money.
    private async Task<bool> IsPractitionersAsync(TenantId space, ActionItem item, CancellationToken cancellationToken) => item.SubjectKind switch
    {
        ActionItemSubjectKind.Booking => PractitionerMoney.PayeeOf(
            await _orders.FindBySubjectRefAsync(space, BookingPaymentOrderId.For(item.SubjectId), cancellationToken).ConfigureAwait(false)) is not null,
        ActionItemSubjectKind.Payment => await PractitionerMoney.PayeeOfPaymentAsync(_payments, _orders, space, new PaymentId(item.SubjectId), cancellationToken).ConfigureAwait(false) is not null,
        ActionItemSubjectKind.Order => await PractitionerMoney.PayeeOfOrderAsync(_orders, space, new OrderId(item.SubjectId), cancellationToken).ConfigureAwait(false) is not null,
        _ => false,
    };
}
