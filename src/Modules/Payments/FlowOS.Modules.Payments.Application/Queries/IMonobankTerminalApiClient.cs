// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Payments.Application.Queries;

/// <summary>
/// #6408 — monobank's Tap-to-Phone status read, <c>GET /api/merchant/t2p/terminal/payment/external/status</c>,
/// authenticated with the studio's own merchant <c>X-Token</c> (passed per call, never held as a default header).
/// READ-ONLY: it can never move money. It is the ONLY evidence a T2P payment settles or fails on (INV-PAY-023) —
/// the callback body is unsigned-as-far-as-we-can-verify and only triggers this read.
/// </summary>
public interface IMonobankTerminalApiClient
{
    /// <returns>
    /// The provider's answer — <see cref="MonobankTerminalStatusKind.NotFound"/> for its 404 (no payment with this
    /// id in the last 90 days) — or <c>null</c> when the read was INCONCLUSIVE: a transport error, a timeout, any
    /// other non-success response, an unreadable body, or a read suppressed by the per-id rate limit monobank asks
    /// for (one per 5 s). Null says nothing about the payment; the caller leaves it alone and asks again.
    /// </returns>
    Task<MonobankTerminalStatusAnswer?> GetPaymentStatusAsync(
        string externalPaymentId, string merchantToken, CancellationToken cancellationToken);

    /// <summary>
    /// #6427/DEC-151 — <c>GET /api/merchant/t2p/terminal/list</c> (monobank acquiring API, `TerminalListResponse`):
    /// the merchant's own registered «Термінал by mono» terminals for this token. UNLIKE
    /// <see cref="GetPaymentStatusAsync"/> this is a WRITE-adjacent read — Connect and Rotate call it to prove the
    /// token before anything is stored — so a rejected token is reported distinctly rather than folded into
    /// "inconclusive": the caller must refuse a bad token, not silently retry it.
    /// </summary>
    Task<MonobankTerminalListResult> ListTerminalsAsync(string merchantToken, CancellationToken cancellationToken);
}

public enum MonobankTerminalStatusKind
{
    Found = 1,
    NotFound = 2,
}

public enum MonobankTerminalListOutcome
{
    Success = 1,
    // monobank's 403 FORBIDDEN — the token itself is invalid. The one outcome that must reach the caller
    // as a hard refusal rather than "try again".
    TokenRejected = 2,
    // Every other failure: transport error, timeout, 4xx/5xx other than FORBIDDEN, an unreadable body.
    // Inconclusive — the caller should let the studio retry, not treat the token as rejected.
    Unavailable = 3,
}

/// <summary>One registered «Термінал by mono». <c>Terminal</c> is the <c>MT…</c> id
/// <see cref="FlowOS.Modules.Payments.Domain.ValueObjects.MonobankTerminalCredential"/> stores; <c>Name</c> is the
/// label monobank's business cabinet shows for it (used only to disambiguate when a token has more than one —
/// picking among several is not resolved by this slice, #6427).</summary>
public sealed record MonobankTerminalListItem(string TerminalId, string Name);

public sealed record MonobankTerminalListResult(MonobankTerminalListOutcome Outcome, IReadOnlyList<MonobankTerminalListItem> Terminals)
{
    public static MonobankTerminalListResult Rejected { get; } = new(MonobankTerminalListOutcome.TokenRejected, []);
    public static MonobankTerminalListResult Unavailable { get; } = new(MonobankTerminalListOutcome.Unavailable, []);
    public static MonobankTerminalListResult Ok(IReadOnlyList<MonobankTerminalListItem> terminals) => new(MonobankTerminalListOutcome.Success, terminals);
}

/// <summary>
/// The fields settlement reads, plus (#6425) <c>Rrn</c>. <c>maskedPan</c>/<c>approvalCode</c> stay deliberately
/// absent — nothing depends on them — but <c>rrn</c> is the one field a refund genuinely needs: monobank's T2P
/// refund deeplink is keyed on the ORIGINAL charge's <c>rrn</c>, not its internal payment id. Like the other
/// statement-derived fields it fills in only once the statement is built, so it may be null on a charge read soon
/// after settlement — a refund attempt must treat that as "not yet refundable", never poll around it.
/// </summary>
public sealed record MonobankTerminalStatusAnswer(
    MonobankTerminalStatusKind Kind,
    string? Status = null,
    long? AmountKopecks = null,
    string? Currency = null,
    string? TransactionId = null,
    string? InternalPaymentId = null,
    string? ResponseCode = null,
    string? ErrorMessage = null,
    string? Terminal = null,
    string? Rrn = null)
{
    public static MonobankTerminalStatusAnswer NotFound { get; } = new(MonobankTerminalStatusKind.NotFound);
}
