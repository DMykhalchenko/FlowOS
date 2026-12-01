// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Application.Security;

namespace FlowOS.Modules.Payments.Application.Commands;

// #5057 — the CANCELLATION status vocabulary, kept apart from MonobankInvoiceStatus on purpose: one reads
// what happened to the charge, this one what happened to a refund of it, and the two answer different
// questions with some of the same words. `success` on an invoice means the client paid; `success` on a
// cancelList entry means the money went back.
//
// It is deliberately SMALLER than its sibling, and that is a statement about the source rather than about
// the effort. The Acquiring doc enumerates the invoice vocabulary; for a cancellation it documents only
// the response SHAPE — { status, createdDate, modifiedDate } — and prints one sample word, "processing"
// (read 2026-09-04). So there is no published list to mirror, and inventing one would be a guess wearing
// a whitelist's clothes.
//
// The three-valued RefundOutcome makes that safe by construction rather than by luck (DEC-069-A ruling
// #6): a word this does not know is Unknown, the attempt stays Pending, and ReconcileStuckRefundsHandler
// asks again. Wrong-but-recoverable in the one direction, never in the other — the answer that cannot be
// walked back is a refund guessed into ConfirmedRejected while the money is genuinely on its way back,
// because the host then refunds it a second time by hand.
public static class MonobankCancelStatus
{
    public const string FailureCode = "monobank.cancel_failed";

    /// <summary>#11291 — monobank answered 400 errCode 1001: the acquiring balance cannot cover the refund.</summary>
    public const string InsufficientFundsCode = "monobank.cancel_insufficient_funds";

    /// <summary>Reads one cancellation status word. Anything unrecognised — including a null — is Unknown.</summary>
    public static RefundResult Read(string? status) => status switch
    {
        "success" => new RefundResult(RefundOutcome.ConfirmedSuccess),

        // "failure" is mapped on the strength of the invoice vocabulary, where it is monobank's own word
        // for a terminal refusal, and NOT on a published cancellation enum — there is none. If monobank
        // refuses a cancellation under some other word, this returns Unknown and the sweep keeps asking:
        // the row is then reaped by the stale-pending sweep and refunded out of band, which is the
        // failure mode we accept in exchange for never double-refunding.
        "failure" => new RefundResult(RefundOutcome.ConfirmedRejected, FailureCode),

        // "processing" is the doc's own sample and is explicitly NOT terminal — a cancellation in flight.
        // Named rather than left to the default so the next reader sees it was considered, exactly as
        // MonobankInvoiceStatus names created/processing/hold.
        _ => new RefundResult(RefundOutcome.Unknown),
    };
}
