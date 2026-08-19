// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Payments.Domain.ValueObjects;

/// <summary>
/// Masked, human-recognizable description of where a tenant's settled funds land (e.g. "IBAN •• 4821 ·
/// ФОП Іванов І.І."). FlowOS neither executes nor reconciles payout — the real account is configured at
/// the bank's own merchant cabinet — so only a display descriptor belongs here, never a full IBAN/PAN.
/// </summary>
public readonly record struct PayoutDestination(string MaskedAccountDisplay, string? RecipientDisplayName);
