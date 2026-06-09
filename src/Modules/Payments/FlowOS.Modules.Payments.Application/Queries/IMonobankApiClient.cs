namespace FlowOS.Modules.Payments.Application.Queries;

/// <summary>
/// Outbound HTTP client for the monobank Acquiring API.
/// Implementations authenticate via X-Token header from MONO_TOKEN env var.
/// </summary>
public interface IMonobankApiClient
{
    /// <summary>
    /// Creates a hosted invoice and returns (invoiceId, pageUrl).
    /// </summary>
    Task<(string InvoiceId, string PageUrl)> CreateInvoiceAsync(
        long amountKopecks, string description, string orderId,
        string webHookUrl, string redirectUrl, CancellationToken cancellationToken);
}
