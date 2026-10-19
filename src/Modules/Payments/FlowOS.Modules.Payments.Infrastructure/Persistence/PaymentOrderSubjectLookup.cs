// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Payments.Infrastructure.Persistence;

public sealed class PaymentOrderSubjectLookup : IPaymentOrderSubjectLookup
{
    private readonly PaymentsDbContext _db;

    public PaymentOrderSubjectLookup(PaymentsDbContext db) => _db = db;

    public async Task<IReadOnlyDictionary<PaymentId, string>> GetCurrentSubjectRefsAsync(
        IReadOnlyCollection<PaymentId> ids, CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
            return new Dictionary<PaymentId, string>();

        var wanted = ids.Distinct().ToList();

        // The LAST element of the order's subject refs, the same way OrderRepository reads «the current subject» (#3991): the list is a field
        // mapped to a primitive collection, so it is addressed by its shadow name.
        var rows = await (
                from payment in _db.Payments.AsNoTracking()
                where wanted.Contains(payment.Id)
                join order in _db.Orders.AsNoTracking() on payment.OrderId equals order.Id
                select new
                {
                    payment.Id,
                    Current = EF.Property<List<string>>(order, "_subjectRefs")[EF.Property<List<string>>(order, "_subjectRefs").Count - 1],
                })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        return rows.ToDictionary(r => r.Id, r => r.Current);
    }
}
