namespace FlowOS.Modules.Payments.Application.Queries;

/// <summary>
/// Outbound HTTP client for the monobank Acquiring API.
/// The merchant X-Token is per-tenant (#2141/#2346) — resolved by the caller via
/// IPaymentProviderCredentialResolver and passed in per call; never held as a default header.
/// </summary>
public interface IMonobankApiClient
{
    /// <summary>
    /// Creates a hosted invoice and returns (invoiceId, pageUrl).
    /// </summary>
    Task<(string InvoiceId, string PageUrl)> CreateInvoiceAsync(
        long amountKopecks, string description, string orderId,
        string webHookUrl, string redirectUrl, string merchantToken, CancellationToken cancellationToken);
}
