// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;

namespace FlowOS.Modules.Payments.Domain.ValueObjects;

/// <summary>
/// The PLAINTEXT monobank Tap-to-Phone credential pair (#6406): the merchant token (<c>X-Token</c>, issued in
/// the monobank business cabinet and shared by all of the merchant's T2P terminals) and the terminal id
/// (<c>MT…</c>) the charge deeplink names. Same shape as <see cref="PrivatBankTerminalCredential"/>: the pair is
/// encoded into one opaque string carried through the single-column <see cref="ProviderCredential"/>, which
/// Application encrypts, and decoded only at the outbound call site. Only the token is a secret, but the two
/// travel together so a connection can never hold one without the other. <see cref="ToString"/> is redacted.
/// monobank's integrator id is deliberately NOT part of this: it identifies FlowOS, not the studio.
/// </summary>
public readonly record struct MonobankTerminalCredential
{
    private const string TerminalIdPrefix = "MT";

    public string MerchantToken { get; }
    public string TerminalId { get; }

    private MonobankTerminalCredential(string merchantToken, string terminalId)
    {
        MerchantToken = merchantToken;
        TerminalId = terminalId;
    }

    /// <summary>Both parts are required, and the terminal id must be a monobank T2P id (<c>MT…</c>) — a
    /// PrivatBank clid or an online-acquiring value pasted here would otherwise connect and fail only at the
    /// first charge.</summary>
    public static MonobankTerminalCredential Create(string merchantToken, string terminalId)
    {
        var token = merchantToken?.Trim() ?? string.Empty;
        var terminal = terminalId?.Trim().ToUpperInvariant() ?? string.Empty;

        if (token.Length == 0
            || terminal.Length <= TerminalIdPrefix.Length
            || !terminal.StartsWith(TerminalIdPrefix, StringComparison.Ordinal))
            throw new InvalidOperationException("payment.monobank_terminal_credential_invalid");

        return new MonobankTerminalCredential(token, terminal);
    }

    /// <summary>The single opaque plaintext string carried through <see cref="ProviderCredential"/>.</summary>
    public string Encode() => JsonSerializer.Serialize(new Payload(MerchantToken, TerminalId));

    /// <summary>Decode the plaintext back to the pair at the outbound call site. Throws the same domain error
    /// as <see cref="Create"/> if the stored value is malformed or missing a part.</summary>
    public static MonobankTerminalCredential Decode(string encoded)
    {
        Payload? payload;
        try
        {
            payload = JsonSerializer.Deserialize<Payload>(encoded);
        }
        catch (JsonException)
        {
            throw new InvalidOperationException("payment.monobank_terminal_credential_invalid");
        }

        if (payload is null)
            throw new InvalidOperationException("payment.monobank_terminal_credential_invalid");

        return Create(payload.MerchantToken ?? string.Empty, payload.TerminalId ?? string.Empty);
    }

    public override string ToString() => "[REDACTED]";

    private sealed record Payload(string? MerchantToken, string? TerminalId);
}
