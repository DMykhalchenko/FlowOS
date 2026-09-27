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
}

public enum MonobankTerminalStatusKind
{
    Found = 1,
    NotFound = 2,
}

/// <summary>
/// The fields settlement reads, no more. <c>maskedPan</c>/<c>approvalCode</c>/<c>rrn</c> are deliberately absent:
/// monobank fills them only once the statement is built, so nothing may depend on them, and the masked card number
/// has no reason to travel further than the provider's response.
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
    string? Terminal = null)
{
    public static MonobankTerminalStatusAnswer NotFound { get; } = new(MonobankTerminalStatusKind.NotFound);
}
