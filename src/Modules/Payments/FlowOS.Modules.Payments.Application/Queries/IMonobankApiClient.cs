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
}

/// <summary>
/// One invoice's status as monobank reports it. <paramref name="RawBody"/> is carried through as the
/// settlement evidence the callback path stores, so a payment settled by re-query records the provider
/// response that settled it rather than an empty string.
/// </summary>
public sealed record MonobankInvoiceStatusResult(string Status, string? FailureCode, string RawBody);
