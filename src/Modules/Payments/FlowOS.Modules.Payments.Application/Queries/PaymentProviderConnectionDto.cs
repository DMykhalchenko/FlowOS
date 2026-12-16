// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Domain.Aggregates;

namespace FlowOS.Modules.Payments.Application.Queries;

public sealed record PaymentProviderConnectionDto(
    Guid Id, string Provider, string Status, int CredentialVersion,
    string? PayoutMaskedAccountDisplay, string? PayoutRecipientDisplayName,
    Guid ConnectedByUserId, DateTimeOffset ConnectedAt, DateTimeOffset UpdatedAt,
    DateTimeOffset? DisconnectedAt, DateTimeOffset? LastVerifiedAt,
    // #6427 — MonobankTerminal only, decoded server-side by the query handler (never the merchant token,
    // INV-PAY-010). Trailing and optional so every other provider's DTO, and every existing positional
    // construction of this record, is unchanged.
    string? TerminalId = null,
    // #6668 — a Connected LiqPay connection whose stored credential is a seeded DEMO placeholder (#3881). It
    // reads as Connected but can never charge, so the booking surfaces must not offer «pay now» against it.
    // Decoded server-side by the query handler and only ever a flag — the key itself never leaves it. Trailing
    // and optional, like TerminalId, so every positional construction of this record is unchanged.
    bool IsDemoPlaceholder = false,
    // #10997 — a LiqPay connection whose payments do not move money: a test key, or the provider's test status was seen.
    bool IsTestMode = false)
{
    public static PaymentProviderConnectionDto From(PaymentProviderConnection c, string? terminalId = null, bool isDemoPlaceholder = false, bool isTestMode = false) => new(
        c.Id.Value, c.Provider.ToString(), c.Status.ToString(), c.CredentialVersion,
        c.PayoutDestination?.MaskedAccountDisplay, c.PayoutDestination?.RecipientDisplayName,
        c.ConnectedByUserId, c.ConnectedAt, c.UpdatedAt,
        c.DisconnectedAt, c.LastVerifiedAt, terminalId, isDemoPlaceholder, isTestMode);
}
