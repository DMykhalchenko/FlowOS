// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Security;

/// <summary>
/// Resolves the refund seam for a given rail — the provider that took the money (#5054, DEC-094 rule 1).
/// </summary>
/// <remarks>
/// A refund goes back through the connection that was charged. Not a preference: refunding through a
/// different provider than the one charged fails at that provider, and on the path where it did NOT fail
/// it would be moving somebody else's money. <c>Payment.Provider</c> already records which rail settled a
/// row — its own comment says "refund dispatch must read THIS field" — and until #5054 nothing did.
///
/// Returning null rather than throwing: the two callers want different answers to an unsupported rail. A
/// host-initiated refund must refuse loudly and before it writes a Pending row; a background sweep must
/// skip the row and move on, because throwing there would abandon every remaining row in the batch.
/// </remarks>
public interface IRefundProviderRegistry
{
    IRefundProvider? For(PaymentProvider? provider);
}
