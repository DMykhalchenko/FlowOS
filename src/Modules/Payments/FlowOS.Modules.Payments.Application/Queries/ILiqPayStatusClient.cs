// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Queries;

/// <summary>#12366 — LiqPay's `action=status` for a charge: a read that moves no money.</summary>
public interface ILiqPayStatusClient
{
    /// <returns>The response body, or null when LiqPay gave no usable answer.</returns>
    /// <exception cref="InvalidOperationException">The payee's credential cannot be used to ask.</exception>
    Task<string?> GetChargeStatusAsync(ConnectionOwner payee, string providerOrderRef, CancellationToken cancellationToken);
}
