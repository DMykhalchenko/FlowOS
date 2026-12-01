// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Web.Payments;

namespace FlowOS.Web.Notifications.ActionItems;

// #8142 — the money a class's open action items stand for: how many bookings still owe and how much, how many refunds are owed and how much.
// The item says THAT something is owed (and the deadline); the sum lives in Payments, so it is composed here, in the Web layer — one read per
// open item, in one scope, only while the item is open (D14-H8, DEC-370). Only items held by a space carry a tenant, which is the space the sum is read in.
public sealed record ClassMoney(int UnpaidCount, long UnpaidKopecks, int RefundCount, long RefundKopecks);

public interface IClassMoneyClient
{
    // Keyed by the class (slot id). A class with nothing owed is absent; the caller treats absence as «no line».
    Task<IReadOnlyDictionary<Guid, ClassMoney>> GetAsync(IReadOnlyList<ActionItemRow> rows, CancellationToken cancellationToken);
}

public sealed class ClassMoneyClient : IClassMoneyClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public ClassMoneyClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<IReadOnlyDictionary<Guid, ClassMoney>> GetAsync(IReadOnlyList<ActionItemRow> rows, CancellationToken cancellationToken)
    {
        // Only what the SPACE holds: a person's own item (a student's) is not the host's money line, whatever tenant it sits in.
        var unpaid = rows.Where(r => r.SlotId.HasValue && r.Item.ForSpace && r.Item.TenantId.HasValue
                                     && r.Item is { Type: ActionItemType.PaymentAwaiting, SubjectKind: ActionItemSubjectKind.Booking }).ToList();
        var refunds = rows.Where(r => r.SlotId.HasValue && r.Item.ForSpace && r.Item.TenantId.HasValue
                                      && r.Item is { Type: ActionItemType.RefundOwed, SubjectKind: ActionItemSubjectKind.Payment }).ToList();
        if (unpaid.Count == 0 && refunds.Count == 0)
            return new Dictionary<Guid, ClassMoney>();

        await using var scope = _scopeFactory.CreateAsyncScope();
        var status = scope.ServiceProvider.GetRequiredService<GetPaymentStatusByOrderIdQueryHandler>();
        var payments = scope.ServiceProvider.GetRequiredService<IPaymentRepository>();

        var debts = new List<(Guid SlotId, long Kopecks)>();
        var owed = new List<(Guid SlotId, long Kopecks)>();
        // A class one of whose reads failed says NOTHING: «2 не оплатили · 350 ₴» with one booking left out is a wrong number, which is worse than no line.
        var unreadable = new HashSet<Guid>();

        foreach (var row in unpaid)
        {
            try
            {
                var view = await status
                    .HandleAsync(
                        new GetPaymentStatusByOrderIdQuery(new TenantId(row.Item.TenantId!.Value), BookingPaymentOrderId.For(row.Item.SubjectId)),
                        cancellationToken)
                    .ConfigureAwait(false);

                debts.Add((row.SlotId!.Value, view.OutstandingKopecks ?? 0));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                unreadable.Add(row.SlotId!.Value);
            }
        }

        foreach (var row in refunds)
        {
            try
            {
                var payment = await payments
                    .FindAsync(new PaymentId(row.Item.SubjectId), new TenantId(row.Item.TenantId!.Value), cancellationToken)
                    .ConfigureAwait(false);
                if (payment is not null)
                    owed.Add((row.SlotId!.Value, (await PaymentDto.FromAsync(payment, payments, cancellationToken).ConfigureAwait(false)).FigureKopecks));
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                unreadable.Add(row.SlotId!.Value);
            }
        }

        return ClassMoneyTally.Of(debts, owed).Where(kv => !unreadable.Contains(kv.Key)).ToDictionary(kv => kv.Key, kv => kv.Value);
    }
}

// The fold, apart from the reads: what each class owes and is owed, from the sums the reads found.
internal static class ClassMoneyTally
{
    // A debt of nothing is an item about to close (its payment just landed): it counts for no one, and its row would say «0 ₴» if it did. A refund of nothing is the same.
    internal static IReadOnlyDictionary<Guid, ClassMoney> Of(
        IEnumerable<(Guid SlotId, long Kopecks)> debts, IEnumerable<(Guid SlotId, long Kopecks)> refunds)
    {
        var bySlot = new Dictionary<Guid, ClassMoney>();
        foreach (var (slotId, kopecks) in debts.Where(d => d.Kopecks > 0))
        {
            var current = bySlot.GetValueOrDefault(slotId, new ClassMoney(0, 0, 0, 0));
            bySlot[slotId] = current with { UnpaidCount = current.UnpaidCount + 1, UnpaidKopecks = current.UnpaidKopecks + kopecks };
        }

        foreach (var (slotId, kopecks) in refunds.Where(r => r.Kopecks > 0))
        {
            var current = bySlot.GetValueOrDefault(slotId, new ClassMoney(0, 0, 0, 0));
            bySlot[slotId] = current with { RefundCount = current.RefundCount + 1, RefundKopecks = current.RefundKopecks + kopecks };
        }

        return bySlot;
    }
}
