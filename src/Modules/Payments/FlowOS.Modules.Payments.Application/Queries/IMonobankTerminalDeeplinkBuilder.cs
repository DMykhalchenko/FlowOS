// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Payments.Application.Queries;

/// <summary>
/// #6407 — builds the universal link that opens monobank's «Термінал by mono» on the operator's phone for one
/// Tap-to-Phone charge (<c>https://terminal.mono.bank/payment/start?…</c>). The integrator id monobank issued to
/// FlowOS is platform configuration (DEC-151), so it is the implementation's to read, never the caller's.
/// </summary>
public interface IMonobankTerminalDeeplinkBuilder
{
    /// <summary>False while the platform holds no integrator id — no charge link can be built, so a caller must
    /// refuse before it writes anything.</summary>
    bool IsConfigured { get; }

    string Build(MonobankTerminalDeeplink request);
}

/// <param name="ExternalPaymentId">The deeplink <c>id</c> — unique per attempt; monobank's status read looks the
/// payment up by it. A link that was opened and not paid cannot be reused, so every attempt carries a new one.</param>
/// <param name="TerminalId">The studio's <c>MT…</c> terminal.</param>
/// <param name="Purpose">Shown to the operator; monobank caps it at 250 characters.</param>
/// <param name="CallbackUrl">Where monobank POSTs the result — both <c>callbackSuccess</c> and <c>callbackFail</c>
/// point here, since the body is only a trigger and settlement reads the status (INV-PAY-023, #6408).</param>
/// <param name="ReturnUrl">Optional universal link that brings the operator back to FlowOS afterwards.</param>
/// <param name="Rrn">#6425 — set only for a refund: the ORIGINAL charge's <c>rrn</c>, monobank's own reference for
/// the transaction being reversed. Null builds the default <c>purchase</c>/<c>nfc</c> charge link (#6407); set,
/// it builds <c>paymentType=refund</c> against this reference instead.</param>
public sealed record MonobankTerminalDeeplink(
    string ExternalPaymentId,
    string TerminalId,
    long AmountKopecks,
    string Purpose,
    string CallbackUrl,
    string? ReturnUrl,
    string? Rrn = null);
