// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Queries;

// What each of a SET of payments was paid FOR — the CURRENT subject ref of the order it settles (the last element of the order's subject
// refs, so a rescheduled order answers with the booking it covers now, not the one it no longer covers) — in one round-trip and across
// tenants, without loading either aggregate. A screen that lists rows about payments («Повернути кошти» is an item about one) wants to
// say what the money was for. A payment that does not exist is absent from the result.
//
// CROSS-TENANT BY DESIGN, and safe only on one precondition: the ids come from rows the caller was ALREADY allowed to read (the space's own
// action items). It is not a way to find a payment by guessing an id, and a caller must not feed it ids from a request.
public interface IPaymentOrderSubjectLookup
{
    Task<IReadOnlyDictionary<PaymentId, string>> GetCurrentSubjectRefsAsync(
        IReadOnlyCollection<PaymentId> ids, CancellationToken cancellationToken);
}
