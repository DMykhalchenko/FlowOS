// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Payments.Domain.ValueObjects;

/// <summary>
/// Human-recognizable, non-sensitive description of a stored card (e.g. "Visa •• 1902"). Neither
/// integrated provider's hosted-page + webhook flow returns full expiry: Monobank's walletData
/// carries only a masked PAN, LiqPay's subscribe callback only a card mask/brand. ExpiryMonth/
/// ExpiryYear are therefore nullable and stay null until a flow that actually supplies them exists —
/// never populate them with a guess.
/// </summary>
public readonly record struct MaskedCardDisplay(string Brand, string Last4, int? ExpiryMonth, int? ExpiryYear);
