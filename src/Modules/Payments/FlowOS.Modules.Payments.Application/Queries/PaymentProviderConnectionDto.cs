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
    string? TerminalId = null)
{
    public static PaymentProviderConnectionDto From(PaymentProviderConnection c, string? terminalId = null) => new(
        c.Id.Value, c.Provider.ToString(), c.Status.ToString(), c.CredentialVersion,
        c.PayoutDestination?.MaskedAccountDisplay, c.PayoutDestination?.RecipientDisplayName,
        c.ConnectedByUserId, c.ConnectedAt, c.UpdatedAt,
        c.DisconnectedAt, c.LastVerifiedAt, terminalId);
}
