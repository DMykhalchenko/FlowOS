// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Application.Queries;

namespace FlowOS.Modules.Payments.Application.Security;

/// <summary>
/// #6427/DEC-151 point 8 — the ONE place Connect and Rotate both go through before a MonobankTerminal
/// credential is stored: monobank's own <c>terminal/list</c> is what proves the merchant token, and its
/// response IS the terminal id — the field this task removes from manual typing
/// (docs/ui/pages/admin/settings/spec.md). A token with no registered terminal, or with MORE than one
/// (monobank's schema anticipates several, each carrying its own <c>name</c>), is refused rather than
/// guessed at — picking among several is a real shape the API allows for but this task does not resolve.
/// </summary>
public interface IMonobankTerminalCredentialVerifier
{
    /// <returns>The single <c>MT…</c> terminal id registered to this token.</returns>
    /// <exception cref="InvalidOperationException">
    /// <c>payment.monobank_terminal_token_rejected</c> — monobank refused the token outright;
    /// <c>payment.monobank_terminal_verification_unavailable</c> — the read was inconclusive (network,
    /// timeout, an unexpected response) and the studio should try again;
    /// <c>payment.monobank_terminal_none_registered</c> — the token has no «Термінал by mono» set up yet;
    /// <c>payment.monobank_terminal_multiple_registered</c> — more than one is registered; picking among
    /// them is not resolved by this slice.
    /// </exception>
    Task<string> ResolveTerminalIdAsync(string merchantToken, CancellationToken cancellationToken);
}

public sealed class MonobankTerminalCredentialVerifier : IMonobankTerminalCredentialVerifier
{
    private readonly IMonobankTerminalApiClient _api;

    public MonobankTerminalCredentialVerifier(IMonobankTerminalApiClient api) => _api = api;

    public async Task<string> ResolveTerminalIdAsync(string merchantToken, CancellationToken cancellationToken)
    {
        var result = await _api.ListTerminalsAsync(merchantToken, cancellationToken).ConfigureAwait(false);

        return result.Outcome switch
        {
            MonobankTerminalListOutcome.TokenRejected =>
                throw new InvalidOperationException("payment.monobank_terminal_token_rejected"),
            MonobankTerminalListOutcome.Unavailable =>
                throw new InvalidOperationException("payment.monobank_terminal_verification_unavailable"),
            _ when result.Terminals.Count == 0 =>
                throw new InvalidOperationException("payment.monobank_terminal_none_registered"),
            _ when result.Terminals.Count > 1 =>
                throw new InvalidOperationException("payment.monobank_terminal_multiple_registered"),
            _ => result.Terminals[0].TerminalId,
        };
    }
}
