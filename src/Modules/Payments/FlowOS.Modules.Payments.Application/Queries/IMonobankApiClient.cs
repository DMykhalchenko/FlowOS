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
}
