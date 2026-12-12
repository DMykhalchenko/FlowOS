// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Payments.Application.Queries;

/// <summary>
/// Outbound HTTP client for the monobank Acquiring API.
/// The merchant X-Token is per-tenant (#2141/#2346) — resolved by the caller via
/// IPaymentProviderCredentialResolver and passed in per call; never held as a default header.
/// </summary>
public interface IMonobankApiClient
{
    /// <summary>
    /// Creates a hosted invoice and returns (invoiceId, pageUrl). When <paramref name="saveCard"/> is
    /// true, the invoice requests card tokenization (saveCardData) — monobank then sends an additional
    /// webhook carrying walletData (cardToken/maskedPan) once the tokenized card status resolves.
    /// </summary>
    Task<(string InvoiceId, string PageUrl)> CreateInvoiceAsync(
        long amountKopecks, string description, string orderId,
        string webHookUrl, string redirectUrl, string merchantToken,
        bool saveCard, string? walletId, CancellationToken cancellationToken);

    /// <summary>
    /// Reads an invoice's authoritative status — GET /api/merchant/invoice/status, which the Acquiring doc
    /// names for exactly this: «Метод перевірки статусу рахунку при розсинхронізації з боку продавця або
    /// відсутності webHookUrl при створенні рахунку». READ-ONLY: it can never move money.
    /// </summary>
    /// <returns>
    /// The provider's answer, or <c>null</c> when the query was INCONCLUSIVE — a transport error, a
    /// non-success response, or a body carrying no status. Null is not "no status": the caller must leave
    /// the payment alone and ask again, because a status query that failed to reach monobank says nothing
    /// about the invoice, and the one answer that cannot be walked back is a guessed failure (#5053).
    /// </returns>
    Task<MonobankInvoiceStatusResult?> GetInvoiceStatusAsync(
        string invoiceId, string merchantToken, CancellationToken cancellationToken);

    /// <summary>
    /// The receipt of a settled invoice — GET /api/merchant/invoice/receipt, a PDF as base64 inside JSON (#11064). READ-ONLY.
    /// </summary>
    /// <returns>The PDF, or <c>null</c> when monobank has none to give: not ready yet, a transport error, a refusal or a body that is no PDF.</returns>
    Task<byte[]?> GetReceiptAsync(string invoiceId, string merchantToken, CancellationToken cancellationToken);

    /// <summary>
    /// Cancels (refunds) a settled invoice — POST /api/merchant/invoice/cancel, «Скасування успішної оплати
    /// рахунку». Unlike <see cref="GetInvoiceStatusAsync"/> this MOVES MONEY, so
    /// <paramref name="extRef"/> is not optional to us even though the API marks it optional: it is the
    /// only field that comes back in the invoice's <c>cancelList</c>, and without it two refunds of one
    /// invoice cannot be told apart afterwards (#5057).
    /// </summary>
    /// <param name="amountKopecks">Minor units — a partial refund. The full amount when equal to the charge.</param>
    /// <returns>
    /// The status word the call answered with, or <c>null</c> when the call was INCONCLUSIVE — a transport
    /// error, a non-success response, or a body carrying no status. Null is never "the refund was refused":
    /// a cancel that we cannot confirm reached monobank may still have landed, and treating that as a
    /// rejection is what re-sends a refund that already went out (DEC-069-A ruling #6).
    /// </returns>
    Task<MonobankCancelResult?> CancelInvoiceAsync(
        string invoiceId, string extRef, long amountKopecks, string merchantToken, CancellationToken cancellationToken);
}

/// <summary>
/// What POST /api/merchant/invoice/cancel answered. <paramref name="RawBody"/> is the evidence.
/// <paramref name="ErrorCode"/> is monobank's <c>errCode</c> of a 400 that names a definite refusal (#11291), null for
/// an answer that carried a status word.
/// </summary>
public sealed record MonobankCancelResult(string Status, string RawBody, string? ErrorCode = null);

/// <summary>
/// One entry of an invoice's <c>cancelList</c> — a single cancellation against that invoice.
/// <paramref name="ExtRef"/> is the merchant's own reference for it, which is how a refund attempt finds
/// ITS entry rather than a sibling's.
/// </summary>
public sealed record MonobankCancelEntry(string? Status, string? ExtRef);

/// <summary>
/// One invoice's status as monobank reports it. <paramref name="RawBody"/> is carried through as the
/// settlement evidence the callback path stores, so a payment settled by re-query records the provider
/// response that settled it rather than an empty string.
/// </summary>
/// <remarks>
/// <paramref name="CancelList"/> is <c>null</c> — not an empty list — for an invoice nobody has refunded,
/// because that is what monobank sends: the field is absent from the body rather than present and empty.
/// Every caller that only asks about the CHARGE (the webhook path, the invoice sweep) therefore sees null,
/// so read it with <c>?.</c> and never <c>.Count</c>. The refund path (#5057) is the only one that looks.
/// One call answers both because it is one endpoint and one object: monobank reports a refund's progress
/// inside the invoice it reverses, never as a resource of its own.
/// </remarks>
public sealed record MonobankInvoiceStatusResult(
    string Status, string? FailureCode, string RawBody, IReadOnlyList<MonobankCancelEntry>? CancelList = null);
